using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M6s;

/// <summary>
/// AAC Cruiserweight M2 (Savage) - Sugar Riot (Territory 1259, CFC 1022).
/// Complete zero-allocation encounter script covering all M06SSugarRiot mechanics.
/// </summary>
public sealed class M6sEncounterScript : EcsEncounterModule
{
    public const string Key = "m6s";
    public const uint MapTerritoryId = 1259u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaHalfExtentYalms = 20f;
    private const float DegToRad = MathF.PI / 180f;

    internal const ushort ModIdRiver = 10;
    internal const short ModPrioRiver = 20;
    internal const ushort ModIdRiverAndLava = 20;
    internal const short ModPrioRiverAndLava = 30;

    // Object IDs (BMR M06SSugarRiotEnums.cs)
    public const uint OidBoss = 0x479Fu;
    public const uint OidPaintBomb = 0x47A0u;
    public const uint OidHeavenBomb = 0x47A1u;
    public const uint OidSweetShot = 0x47A2u;
    public const uint OidTempestPiece = 0x47A3u;
    public const uint OidMouthwateringMorbol = 0x47A4u;
    public const uint OidCandiedSuccubus = 0x47A5u;
    public const uint OidMu = 0x47A7u;
    public const uint OidYan = 0x47A8u;
    public const uint OidJabberwock = 0x47A9u;
    public const uint OidFeatherRay = 0x47AAu;
    public const uint OidGimmeCat = 0x47ABu;
    public const uint OidWaterVoidzone = 0x1EBD91u;
    public const uint OidMousseDripVoidzone = 0x1EBD92u;

    // Action IDs (BMR M06SSugarRiotEnums.cs)
    public const uint AidMousseMural = 42684u;

    public const uint AidColorRiot1 = 42641u;
    public const uint AidColorRiot2 = 42642u;
    public const uint AidCoolBomb = 42643u;
    public const uint AidWarmBomb = 42644u;

    public const uint AidWingmark = 42614u;
    public const uint AidColorClashVisual1 = 42637u;
    public const uint AidColorClashVisual2 = 42635u;
    public const uint AidColorClash1 = 42639u;
    public const uint AidColorClash2 = 42640u;

    public const uint AidBadBreath = 42628u;
    public const uint AidBurst1 = 42619u;
    public const uint AidBurst2 = 42617u;
    public const uint AidDarkMist = 42629u;
    public const uint AidRush = 42630u;

    public const uint AidDoubleStyle3 = 42631u;
    public const uint AidDoubleStyle5 = 42633u;

    public const uint AidStickyMousseVisual = 42645u;
    public const uint AidStickyMousse = 42646u;
    public const uint AidBurstStickyMousse = 42647u;

    public const uint AidSprayPain1 = 42657u;
    public const uint AidSprayPain2 = 39468u;
    public const uint AidBrulee = 42658u;
    public const uint AidCrowdBrulee = 39469u;
    public const uint AidPuddingGraf = 42678u;

    public const uint AidSoulSugar = 42661u;
    public const uint AidICraveViolence = 42673u;
    public const uint AidWaterIII = 42671u;
    public const uint AidManxomeWindersnatch = 42669u;
    public const uint AidReadyOreNot = 42666u;
    public const uint AidHangryHiss = 42674u;
    public const uint AidOreRigato = 42668u;

    public const uint AidTasteOfThunderAoe = 42653u;
    public const uint AidTasteOfThunderSpread = 42634u;
    public const uint AidTasteOfFire = 42632u;
    public const uint AidHighlightning = 42651u;
    public const uint AidLightningBolt = 42650u;
    public const uint AidLightningStorm = 42654u;
    public const uint AidLevinDrop = 42655u;
    public const uint AidLevinMerengue = 42656u;
    public const uint AidPuddingPartyVisual = 42605u;
    public const uint AidPuddingParty = 42681u;

    public const uint AidMousseDrip = 42680u;
    public const uint AidMoussacreVisual = 42682u;
    public const uint AidMoussacre = 42683u;
    public const uint AidExplosion = 42659u;
    public const uint AidUnmitigatedExplosion = 42660u;

    public const uint AidArtisticAnarchy = 42685u;
    public const uint AidBurstEnrage2 = 42686u;
    public const uint AidBurstEnrage1 = 42687u;
    public const uint AidBadBreathEnrage = 42688u;
    public const uint AidDarkMistEnrage = 42689u;
    public const uint AidRushEnrage = 42690u;

    // Headmarker Icon IDs
    public const uint IconManxomeWindersnatch = 23u;
    public const uint IconLightningStorm = 602u;
    public const uint IconPuddingParty = 305u;
    public const uint IconMousseDrip = 316u;

    // Tether IDs
    public const uint TetherDoubleStyle1 = 319u;
    public const uint TetherDoubleStyle2 = 320u;
    public const uint TetherWaterIII = 17u;

    // Status IDs
    public const uint SidBurningUp = 4448u;
    public const uint SidSweltering = 4449u;
    public const uint SidWingmark = 4450u;
    public const uint SidWarmTint = 4451u;
    public const uint SidCoolTint = 4452u;
    public const uint SidHeatingUp = 4454u;
    public const uint SidHuffyCat = 4457u;
    public const uint SidStun = 4163u;

    private const ushort TimelineSpawn = 0x11D1;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M6sEncounterScript()
        : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtentYalms, ArenaHalfExtentYalms))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtentYalms, ArenaHalfExtentYalms));

        b.SimpleAoe(AidSprayPain1, HazardShape.Circle, 10f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7f);
        b.SimpleAoe(AidSprayPain2, HazardShape.Circle, 10f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 8.5f);
        b.SimpleAoe(AidBurst1, HazardShape.Circle, 10f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 1f);
        b.SimpleAoe(AidBurst2, HazardShape.Circle, 10f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 1f);
        b.SimpleAoe(AidICraveViolence, HazardShape.Circle, 6f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3f);
        b.SimpleAoe(AidTasteOfThunderAoe, HazardShape.Circle, 3f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3f);
        b.SimpleAoe(AidLightningBolt, HazardShape.Circle, 4f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3f);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidMousseMural, severity: 3, hintCode: "mousse_mural");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidHangryHiss, severity: 3, hintCode: "hangry_hiss");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidOreRigato, severity: 3, hintCode: "ore_rigato");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidReadyOreNot, severity: 3, hintCode: "ready_ore_not");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidArtisticAnarchy, severity: 5, hintCode: "enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBurstEnrage1, severity: 5, hintCode: "enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBurstEnrage2, severity: 5, hintCode: "enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBadBreathEnrage, severity: 5, hintCode: "enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDarkMistEnrage, severity: 5, hintCode: "enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRushEnrage, severity: 5, hintCode: "enrage");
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
        // Standard built-in components
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 8f, 0f, actionId: AidWaterIII, iconId: 0u, tetherId: TetherWaterIII, isTankBuster: false, defaultDurationSec: 7.3f));
        ActivatePersistentComponent(new VoidzoneComponent(this, 9f, entityDataId: OidWaterVoidzone, dropActionId: AidWaterIII));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidPuddingGraf, 6f));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: OidMousseDripVoidzone, dropActionId: AidMousseDrip));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 8f, 0f, actionId: AidLightningStorm, iconId: IconLightningStorm, tetherId: 0u, isTankBuster: false, defaultDurationSec: 9.1f));

        // Custom zero-allocation components
        ActivatePersistentComponent(new ColorRiotComponent(this));
        ActivatePersistentComponent(new WingmarkComponent(this));
        ActivatePersistentComponent(new ColorClashComponent(this));
        ActivatePersistentComponent(new SingleDoubleStyleComponent(this));
        ActivatePersistentComponent(new StickyMousseComponent(this));
        ActivatePersistentComponent(new HeatingBurningUpComponent(this));
        ActivatePersistentComponent(new QuicksandComponent(this));
        ActivatePersistentComponent(new AddPhaseComponent(this));
        ActivatePersistentComponent(new ArenaChangesComponent(this));
        ActivatePersistentComponent(new HighlightningAndStormComponent(this));
        ActivatePersistentComponent(new MousseDripAndPuddingComponent(this));
    }

    private static ArenaCutout RectFromQuad(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        var center = (a + b + c + d) * 0.25f;
        var edge1 = b - a;
        var edge2 = c - b;
        var halfLen = edge1.Length() * 0.5f;
        var halfWid = edge2.Length() * 0.5f;
        var facing = MechanicsMath.FacingFromDirection(edge1);
        return ArenaCutout.Rect(center, halfWid, halfLen, facing);
    }

    /// <summary>
    /// Color Riot proximity tankbusters (Warm/Cool closest &amp; furthest tethers).
    /// </summary>
    private sealed class ColorRiotComponent : EncounterComponent
    {
        private bool _active;
        private bool _warmClose;
        private float _activationSec;
        private ulong _sourceEntityId;
        private PartyBitMask _warmMask;
        private PartyBitMask _coolMask;
        private int _resolveCount;

        public ColorRiotComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _warmClose = false;
            _activationSec = 0f;
            _sourceEntityId = 0UL;
            _warmMask = PartyBitMask.Empty;
            _coolMask = PartyBitMask.Empty;
            _resolveCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidColorRiot1);
            sink.RegisterOwnedActionId(AidColorRiot2);
            sink.RegisterOwnedActionId(AidCoolBomb);
            sink.RegisterOwnedActionId(AidWarmBomb);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidColorRiot1 or AidColorRiot2)
            {
                _active = true;
                _warmClose = cast.ActionId == AidColorRiot2;
                _sourceEntityId = caster.EntityId;
                _activationSec = nowSec + 7.1f;
                _resolveCount = 0;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidWarmBomb or AidCoolBomb)
            {
                _resolveCount++;
                if (_resolveCount >= 2)
                    _active = false;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var slot = actor.PartySlot;
            if ((uint)slot >= 8u)
                return;
            if (status.StatusId == SidWarmTint)
                _warmMask = _warmMask.With(slot);
            else if (status.StatusId == SidCoolTint)
                _coolMask = _coolMask.With(slot);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var slot = actor.PartySlot;
            if ((uint)slot >= 8u)
                return;
            if (status.StatusId == SidWarmTint)
                _warmMask = _warmMask.Without(slot);
            else if (status.StatusId == SidCoolTint)
                _coolMask = _coolMask.Without(slot);
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _activationSec + 2.0f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || !world.HasPrimaryBoss)
                return;

            var bossPos = world.PrimaryBoss.PosXZ;
            var closestIdx = -1;
            var furthestIdx = -1;
            var closestDistSq = float.MaxValue;
            var furthestDistSq = float.MinValue;

            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var p = ref world.Party[i];
                if (p.IsDead)
                    continue;
                var dSq = Vector2.DistanceSquared(p.PosXZ, bossPos);
                if (dSq < closestDistSq)
                {
                    closestDistSq = dSq;
                    closestIdx = i;
                }
                if (dSq > furthestDistSq)
                {
                    furthestDistSq = dSq;
                    furthestIdx = i;
                }
            }

            // Warm Tint increases Warm Bomb damage -> take Cool Bomb; Cool Tint increases Cool Bomb damage -> take Warm Bomb.
            var selfSlot = world.PlayerSlot;
            var wantClose = (uint)selfSlot < 8u && ((_warmMask.Has(selfSlot) && !_warmClose) || (_coolMask.Has(selfSlot) && _warmClose));
            var wantFar = (uint)selfSlot < 8u && ((_warmMask.Has(selfSlot) && _warmClose) || (_coolMask.Has(selfSlot) && !_warmClose));

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.TankBuster,
                SourceEntityId = _sourceEntityId,
                ActionOrStatusId = _warmClose ? AidColorRiot2 : AidColorRiot1,
                TriggerAtSec = _activationSec,
                Severity = 4,
                HintCode = wantClose ? "color_riot_bait_close" : (wantFar ? "color_riot_bait_far" : "color_riot_proximity_tb")
            });

            var start = MathF.Max(world.NowSec, _activationSec - 0.35f);
            if (wantClose)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = bossPos,
                    RadiusYalms = 2.5f,
                    TargetEntityId = _sourceEntityId,
                    TargetPartyMask = PartyBitMask.FromSlot(selfSlot),
                    Weight = 4.5f,
                    StartSec = world.NowSec,
                    EndSec = _activationSec,
                    IsMandatory = true
                });
            }
            else if (wantFar)
            {
                var away = world.Player.PosXZ - bossPos;
                var len = away.Length();
                var dir = len > 0.1f ? away / len : new Vector2(0f, -1f);
                var farAnchor = ArenaCenterXZ + dir * 17f;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = farAnchor,
                    RadiusYalms = 3f,
                    TargetPartyMask = PartyBitMask.FromSlot(selfSlot),
                    Weight = 4.5f,
                    StartSec = world.NowSec,
                    EndSec = _activationSec,
                    IsMandatory = true
                });
            }

            if (closestIdx >= 0 && world.Party[closestIdx].EntityId != world.Player.EntityId)
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    world.Party[closestIdx].PosXZ, 4f, start, _activationSec,
                    HazardCertainty.AllyOwnedDynamic, world.Party[closestIdx].EntityId, 0x61000001u, dangerWeight: 3f, actionId: _warmClose ? AidColorRiot2 : AidColorRiot1));
            }
            if (furthestIdx >= 0 && furthestIdx != closestIdx && world.Party[furthestIdx].EntityId != world.Player.EntityId)
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    world.Party[furthestIdx].PosXZ, 4f, start, _activationSec,
                    HazardCertainty.AllyOwnedDynamic, world.Party[furthestIdx].EntityId, 0x61000002u, dangerWeight: 3f, actionId: _warmClose ? AidColorRiot2 : AidColorRiot1));
            }
        }
    }

    /// <summary>
    /// Wingmark directional forward knockback (34y along facing when remaining &lt; 8.7s).
    /// </summary>
    private sealed class WingmarkComponent : EncounterComponent
    {
        private PartyBitMask _wingmarkMask;
        private PartyBitMask _stunMask;
        private readonly float[] _expireAt = new float[8];

        public WingmarkComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _wingmarkMask = PartyBitMask.Empty;
            _stunMask = PartyBitMask.Empty;
            Array.Clear(_expireAt, 0, _expireAt.Length);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWingmark);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var slot = actor.PartySlot;
            if ((uint)slot >= 8u)
                return;
            if (status.StatusId == SidWingmark)
            {
                _wingmarkMask = _wingmarkMask.With(slot);
                _expireAt[slot] = nowSec + status.RemainingSec;
            }
            else if (status.StatusId == SidStun)
            {
                _stunMask = _stunMask.With(slot);
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var slot = actor.PartySlot;
            if ((uint)slot >= 8u)
                return;
            if (status.StatusId == SidWingmark)
            {
                _wingmarkMask = _wingmarkMask.Without(slot);
                _expireAt[slot] = 0f;
            }
            else if (status.StatusId == SidStun)
            {
                _stunMask = _stunMask.Without(slot);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfSlot = world.PlayerSlot;
            if ((uint)selfSlot >= 8u || !_wingmarkMask.Has(selfSlot))
                return;

            var rem = _expireAt[selfSlot] - world.NowSec;
            if (rem > 8.7f || rem < -0.5f)
                return;

            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = world.Player.PosXZ,
                DirectionRad = world.Player.FacingRad,
                DistanceYalms = 34f,
                StartSec = world.NowSec,
                EndSec = _expireAt[selfSlot],
                IsRadial = false,
                ImmuneCanNegate = true,
                TargetPartyMask = _wingmarkMask
            });
        }
    }

    /// <summary>
    /// Color Clash stored partner stacks (ColorClash1) or light party stacks (ColorClash2).
    /// Activates on Stun status gain and clears on EventCast resolution.
    /// </summary>
    private sealed class ColorClashComponent : EncounterComponent
    {
        private bool _hasStored;
        private bool _partnerStack;
        private bool _active;
        private float _activationSec;
        private int _hitsInWave;
        private float _firstHitSec;

        public ColorClashComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _hasStored = false;
            _partnerStack = false;
            _active = false;
            _activationSec = 0f;
            _hitsInWave = 0;
            _firstHitSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidColorClashVisual1);
            sink.RegisterOwnedActionId(AidColorClashVisual2);
            sink.RegisterOwnedActionId(AidColorClash1);
            sink.RegisterOwnedActionId(AidColorClash2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidColorClashVisual1 or AidColorClashVisual2)
            {
                _hasStored = true;
                _partnerStack = cast.ActionId == AidColorClashVisual1;
                _active = false;
                _hitsInWave = 0;
                _firstHitSec = 0f;
                _activationSec = nowSec + 21.1f;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (_hasStored && !_active && status.StatusId == SidStun)
                _active = true;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidColorClash1 or AidColorClash2 && _hasStored)
            {
                if (_hitsInWave == 0)
                    _firstHitSec = nowSec;
                _hitsInWave++;
                var expected = _partnerStack ? 4 : 2;
                if (_hitsInWave >= expected)
                {
                    _hasStored = false;
                    _active = false;
                    _hitsInWave = 0;
                    _firstHitSec = 0f;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_hasStored && (_hitsInWave > 0 ? world.NowSec > _firstHitSec + 0.5f : world.NowSec > _activationSec + 3.0f))
            {
                _hasStored = false;
                _active = false;
                _hitsInWave = 0;
                _firstHitSec = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_hasStored)
                return;

            var aid = _partnerStack ? AidColorClash1 : AidColorClash2;
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Mitigation,
                ActionOrStatusId = aid,
                TriggerAtSec = _activationSec,
                Severity = _active ? (byte)4 : (byte)2,
                HintCode = _partnerStack ? "color_clash_partner_stack" : "color_clash_light_party_stack"
            });

            if (!_active)
                return;

            var maxAnchors = _partnerStack ? 4 : 2;
            Span<int> anchorIdx = stackalloc int[4];
            Span<PartyPosition> anchorPositions = stackalloc PartyPosition[4];
            var anchorCount = 0;
            var selfAnchorIdx = -1;
            var selfId = world.Player.EntityId;
            var selfSlot = world.PlayerSlot;

            for (var i = 0; i < world.Party.Length && anchorCount < maxAnchors; i++)
            {
                ref readonly var member = ref world.Party[i];
                if (member.IsDead)
                    continue;
                var match = _partnerStack
                    ? (member.Role is JobRole.Tank or JobRole.Healer)
                    : (member.Role == JobRole.Healer);
                if (!match)
                    continue;
                if (member.EntityId == selfId)
                    selfAnchorIdx = anchorCount;
                anchorIdx[anchorCount] = i;
                anchorPositions[anchorCount] = member.PartyPosition;
                anchorCount++;
            }

            if (anchorCount == 0)
                return;

            var hazStart = MathF.Max(world.NowSec, _activationSec - 0.35f);
            if (selfAnchorIdx >= 0)
            {
                for (var k = 0; k < anchorCount; k++)
                {
                    if (k == selfAnchorIdx)
                        continue;
                    ref readonly var other = ref world.Party[anchorIdx[k]];
                    sink.SubmitHazard(HazardSpec.Circle(
                        other.PosXZ, 6f, hazStart, _activationSec,
                        HazardCertainty.AllyOwnedDynamic, other.EntityId, aid ^ unchecked((uint)other.EntityId),
                        dangerWeight: 2.5f, actionId: aid));
                }
                return;
            }

            var slots = default(SlotCandidateBuffer8);
            var slotAllowed = PartyBitMask.All8;
            var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                ? world.Player.PartyPosition.ToMask()
                : PartyPositionMask.None;
            var myGroupIdx = -1;
            var hasGrouping = false;
            var mode = _partnerStack ? PartyGroupingMode.PartnerPairs : PartyGroupingMode.LightParty;
            byte perSlot = (byte)(_partnerStack ? 1 : 3);

            for (var k = 0; k < anchorCount; k++)
            {
                ref readonly var anchor = ref world.Party[anchorIdx[k]];
                var anchorSlot = anchor.PartySlot >= 0 ? anchor.PartySlot : anchorIdx[k];
                if ((uint)anchorSlot < 8u && anchorSlot != selfSlot)
                    slotAllowed = slotAllowed.Without(anchorSlot);

                var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                    mode, anchorPositions[..anchorCount], k, out var groupMask);
                if (resolved)
                {
                    hasGrouping = true;
                    if (selfPosBit != PartyPositionMask.None && (groupMask & selfPosBit) != PartyPositionMask.None)
                        myGroupIdx = k;
                }

                slots[k] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)k,
                    AnchorXZ = anchor.PosXZ,
                    CoreRadiusYalms = 5.0f,
                    PairGroupId = (byte)(k + 1),
                    AllowedPositions = resolved ? groupMask : PartyPositionMask.All,
                    IsVitalSlot = true,
                    MinSoakers = perSlot,
                    MaxSoakers = perSlot
                };
            }

            if (hasGrouping && myGroupIdx >= 0)
            {
                for (var k = 0; k < anchorCount; k++)
                {
                    if (k == myGroupIdx)
                        continue;
                    ref readonly var other = ref world.Party[anchorIdx[k]];
                    sink.SubmitHazard(HazardSpec.Circle(
                        other.PosXZ, 6f, hazStart, _activationSec,
                        HazardCertainty.AllyOwnedDynamic, other.EntityId, aid ^ unchecked((uint)other.EntityId),
                        dangerWeight: 2.5f, actionId: aid));
                }
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = aid,
                StageIndex = 0,
                Mode = SlotAssignmentMode.RoleBalancedPairStack,
                SlotCount = (byte)anchorCount,
                Slots = slots,
                ResolveAtSec = _activationSec,
                AllowedPartyMask = slotAllowed
            });
        }
    }

    /// <summary>
    /// Single/Double Style tether-triggered hazards (PaintBomb, HeavenBomb, SweetShot, Morbol, Succubus).
    /// </summary>
    private sealed class SingleDoubleStyleComponent : EncounterComponent
    {
        private struct Entry
        {
            public HazardShape Shape;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Param1;
            public float Param2;
            public float StartSec;
            public float EndSec;
            public uint ActionId;
        }

        private readonly Entry[] _entries = new Entry[16];
        private int _count;

        public SingleDoubleStyleComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBadBreath);
            sink.RegisterOwnedActionId(AidDarkMist);
            sink.RegisterOwnedActionId(AidRush);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId is not (TetherDoubleStyle1 or TetherDoubleStyle2) || _count >= _entries.Length)
                return;

            switch (source.DataId)
            {
                case OidPaintBomb:
                    _entries[_count++] = new Entry { Shape = HazardShape.Circle, OriginXZ = source.PosXZ, Param1 = 15f, StartSec = nowSec, EndSec = nowSec + 13.1f, ActionId = AidBurst1 };
                    break;
                case OidHeavenBomb:
                    _entries[_count++] = new Entry
                    {
                        Shape = HazardShape.Circle,
                        OriginXZ = source.PosXZ + (16f * MechanicsMath.DirectionFromFacing(source.FacingRad)),
                        Param1 = 15f,
                        StartSec = nowSec,
                        EndSec = nowSec + 13.1f,
                        ActionId = AidBurst1
                    };
                    break;
                case OidSweetShot:
                    _entries[_count++] = new Entry
                    {
                        Shape = HazardShape.Rect,
                        OriginXZ = source.PosXZ,
                        FacingRad = source.FacingRad,
                        Param1 = 60f,
                        Param2 = 3.5f,
                        StartSec = nowSec,
                        EndSec = nowSec + 7.2f,
                        ActionId = AidRush
                    };
                    break;
                case OidMouthwateringMorbol:
                    _entries[_count++] = new Entry
                    {
                        Shape = HazardShape.Cone,
                        OriginXZ = source.PosXZ,
                        FacingRad = source.FacingRad,
                        Param1 = 50f,
                        Param2 = 50f * DegToRad,
                        StartSec = nowSec,
                        EndSec = nowSec + 13.1f,
                        ActionId = AidBadBreath
                    };
                    break;
                case OidCandiedSuccubus:
                    _entries[_count++] = new Entry { Shape = HazardShape.Circle, OriginXZ = source.PosXZ, Param1 = 30f, StartSec = nowSec, EndSec = nowSec + 13.1f, ActionId = AidDarkMist };
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidBurst1 or AidBurst2 or AidBadBreath or AidRush or AidDarkMist)
                _count = 0;
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 1.5f)
                {
                    _entries[i] = _entries[--_count];
                    _entries[_count] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                var id = 0x62000000u | (uint)i;
                if (e.Shape == HazardShape.Circle)
                    sink.SubmitHazard(HazardSpec.Circle(e.OriginXZ, e.Param1, e.StartSec, e.EndSec, id: id, dangerWeight: 2f, actionId: e.ActionId));
                else if (e.Shape == HazardShape.Cone)
                    sink.SubmitHazard(HazardSpec.Cone(e.OriginXZ, e.FacingRad, e.Param1, e.Param2, e.StartSec, e.EndSec, id: id, dangerWeight: 2f, actionId: e.ActionId));
                else if (e.Shape == HazardShape.Rect)
                    sink.SubmitHazard(HazardSpec.Rect(e.OriginXZ, e.FacingRad, e.Param1, e.Param2, e.StartSec, e.EndSec, id: id, dangerWeight: 2f, actionId: e.ActionId));
            }
        }
    }

    /// <summary>
    /// Sticky Mousse non-tank spread (4y) followed by 4-man stack (4y).
    /// </summary>
    private sealed class StickyMousseComponent : EncounterComponent
    {
        private bool _spreadsActive;
        private float _spreadEndSec;
        private readonly ulong[] _stackTargetIds = new ulong[2];
        private int _stackTargetCount;
        private float _stackEndSec;
        private int _burstHits;
        private float _burstFirstHitSec;

        public StickyMousseComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _spreadsActive = false;
            _spreadEndSec = 0f;
            _stackTargetCount = 0;
            Array.Clear(_stackTargetIds, 0, _stackTargetIds.Length);
            _stackEndSec = 0f;
            _burstHits = 0;
            _burstFirstHitSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidStickyMousseVisual);
            sink.RegisterOwnedActionId(AidStickyMousse);
            sink.RegisterOwnedActionId(AidBurstStickyMousse);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidStickyMousseVisual)
            {
                _spreadsActive = true;
                _spreadEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.6f) + 0.8f;
                _stackTargetCount = 0;
                Array.Clear(_stackTargetIds, 0, _stackTargetIds.Length);
                _burstHits = 0;
                _burstFirstHitSec = 0f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidStickyMousse)
            {
                _spreadsActive = false;
                if (cast.TargetEntityId != 0UL)
                {
                    var exists = false;
                    for (var i = 0; i < _stackTargetCount; i++)
                    {
                        if (_stackTargetIds[i] == cast.TargetEntityId)
                        {
                            exists = true;
                            break;
                        }
                    }
                    if (!exists && _stackTargetCount < _stackTargetIds.Length)
                        _stackTargetIds[_stackTargetCount++] = cast.TargetEntityId;
                    _stackEndSec = nowSec + 6.0f;
                }
            }
            else if (cast.ActionId == AidBurstStickyMousse && _stackTargetCount > 0)
            {
                if (_burstHits == 0)
                    _burstFirstHitSec = nowSec;
                _burstHits++;
                if (cast.TargetEntityId != 0UL)
                {
                    for (var i = _stackTargetCount - 1; i >= 0; i--)
                    {
                        if (_stackTargetIds[i] == cast.TargetEntityId)
                        {
                            _stackTargetIds[i] = _stackTargetIds[--_stackTargetCount];
                            _stackTargetIds[_stackTargetCount] = 0UL;
                            break;
                        }
                    }
                }
                if (_burstHits >= 2 || _stackTargetCount == 0)
                {
                    _stackTargetCount = 0;
                    Array.Clear(_stackTargetIds, 0, _stackTargetIds.Length);
                    _burstHits = 0;
                    _burstFirstHitSec = 0f;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_spreadsActive && world.NowSec > _spreadEndSec + 1.5f)
                _spreadsActive = false;
            if (_stackTargetCount > 0 && (_burstHits > 0 ? world.NowSec > _burstFirstHitSec + 0.5f : world.NowSec > _stackEndSec + 1.5f))
            {
                _stackTargetCount = 0;
                Array.Clear(_stackTargetIds, 0, _stackTargetIds.Length);
                _burstHits = 0;
                _burstFirstHitSec = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_spreadsActive)
            {
                var selfId = world.Player.EntityId;
                var start = MathF.Max(world.NowSec, _spreadEndSec - 0.35f);
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var p = ref world.Party[i];
                    if (p.IsDead || p.Role == JobRole.Tank || p.EntityId == selfId)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(
                        p.PosXZ, 4f, start, _spreadEndSec,
                        HazardCertainty.AllyOwnedDynamic, p.EntityId, 0x63000000u | (uint)i, dangerWeight: 2f, actionId: AidStickyMousse));
                }
                return;
            }

            if (_stackTargetCount == 0)
                return;

            var selfEntityId = world.Player.EntityId;
            var selfSlot = world.PlayerSlot;
            Span<ulong> validIds = stackalloc ulong[2];
            Span<Vector2> validPos = stackalloc Vector2[2];
            Span<PartyPosition> carrierPositions = stackalloc PartyPosition[2];
            var validCount = 0;
            var selfCarrierIdx = -1;

            for (var i = 0; i < _stackTargetCount && validCount < 2; i++)
            {
                if (_stackTargetIds[i] == 0UL || !world.TryFindActor(_stackTargetIds[i], out var target) || target.IsDead)
                    continue;
                if (target.EntityId == selfEntityId)
                    selfCarrierIdx = validCount;
                validIds[validCount] = target.EntityId;
                validPos[validCount] = target.PosXZ;
                carrierPositions[validCount] = target.PartyPosition;
                validCount++;
            }

            if (validCount == 0)
                return;

            var hazStart = MathF.Max(world.NowSec, _stackEndSec - 0.35f);
            if (validCount == 1)
            {
                if (selfCarrierIdx < 0)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = validPos[0],
                        RadiusYalms = 3.5f,
                        TargetEntityId = validIds[0],
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 4.5f,
                        StartSec = world.NowSec,
                        EndSec = _stackEndSec,
                        IsMandatory = true
                    });
                }
                return;
            }

            // 2 simultaneous Sticky Mousse 4-man stacks: separate carriers & assign LPs/roles cleanly.
            if (selfCarrierIdx >= 0)
            {
                var otherIdx = 1 - selfCarrierIdx;
                sink.SubmitHazard(HazardSpec.Circle(
                    validPos[otherIdx], 4.5f, hazStart, _stackEndSec,
                    HazardCertainty.DeterministicStatic, validIds[otherIdx], AidBurstStickyMousse ^ unchecked((uint)validIds[otherIdx]),
                    dangerWeight: 2.5f, actionId: AidBurstStickyMousse));
                return;
            }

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
                    PartyGroupingMode.Auto, carrierPositions[..validCount], k, out var groupMask);
                if (resolved)
                {
                    hasGrouping = true;
                    if (selfPosBit != PartyPositionMask.None && (groupMask & selfPosBit) != PartyPositionMask.None)
                        myGroupIdx = k;
                }

                slots[k] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)k,
                    AnchorXZ = validPos[k],
                    CoreRadiusYalms = 3.5f,
                    AllowedPositions = resolved ? groupMask : PartyPositionMask.All,
                    IsVitalSlot = true,
                    MinSoakers = 3,
                    MaxSoakers = 3
                };
            }

            if (hasGrouping && myGroupIdx >= 0)
            {
                var otherIdx = 1 - myGroupIdx;
                sink.SubmitHazard(HazardSpec.Circle(
                    validPos[otherIdx], 4.5f, hazStart, _stackEndSec,
                    HazardCertainty.DeterministicStatic, validIds[otherIdx], AidBurstStickyMousse ^ unchecked((uint)validIds[otherIdx]),
                    dangerWeight: 2.5f, actionId: AidBurstStickyMousse));
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = AidBurstStickyMousse,
                StageIndex = 0,
                Mode = SlotAssignmentMode.RoleBalancedPairStack,
                SlotCount = (byte)validCount,
                Slots = slots,
                ResolveAtSec = _stackEndSec,
                AllowedPartyMask = slotAllowed
            });
        }
    }

    /// <summary>
    /// Desert Heating Up (15y defamation spread), Burning Up (6y 6-man stack), and Sweltering bleed hint.
    /// </summary>
    private sealed class HeatingBurningUpComponent : EncounterComponent
    {
        private PartyBitMask _heatingMask;
        private readonly float[] _heatingExpire = new float[8];
        private int _burningSlot = -1;
        private float _burningExpire;
        private PartyBitMask _swelteringMask;

        public HeatingBurningUpComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _heatingMask = PartyBitMask.Empty;
            Array.Clear(_heatingExpire, 0, _heatingExpire.Length);
            _burningSlot = -1;
            _burningExpire = 0f;
            _swelteringMask = PartyBitMask.Empty;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBrulee);
            sink.RegisterOwnedActionId(AidCrowdBrulee);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var slot = actor.PartySlot;
            if ((uint)slot >= 8u)
                return;

            switch (status.StatusId)
            {
                case SidHeatingUp:
                    _heatingMask = _heatingMask.With(slot);
                    _heatingExpire[slot] = nowSec + status.RemainingSec;
                    break;
                case SidBurningUp:
                    _burningSlot = slot;
                    _burningExpire = nowSec + status.RemainingSec;
                    break;
                case SidSweltering:
                    _swelteringMask = _swelteringMask.With(slot);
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
                case SidHeatingUp:
                    _heatingMask = _heatingMask.Without(slot);
                    _heatingExpire[slot] = 0f;
                    break;
                case SidBurningUp:
                    if (_burningSlot == slot)
                    {
                        _burningSlot = -1;
                        _burningExpire = 0f;
                    }
                    break;
                case SidSweltering:
                    _swelteringMask = _swelteringMask.Without(slot);
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidCrowdBrulee)
            {
                _burningSlot = -1;
                _burningExpire = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (!_swelteringMask.IsEmpty)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.HealCheck,
                    ActionOrStatusId = SidSweltering,
                    TargetPartyMask = _swelteringMask,
                    TriggerAtSec = now + 2f,
                    Severity = 2,
                    HintCode = "sweltering_bleed"
                });
            }

            var selfSlot = world.PlayerSlot;
            var forbiddenForStack = PartyBitMask.Empty;
            for (var s = 0; s < 8; s++)
            {
                if (!_heatingMask.Has(s))
                    continue;
                var rem = _heatingExpire[s] - now;
                if (rem > 8f || rem < -0.5f)
                    continue;

                forbiddenForStack = forbiddenForStack.With(s);
                if (s == selfSlot)
                    continue;
                if (world.TryGetPartyMember(s, out var member) && !member.IsDead)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        member.PosXZ, 15f, MathF.Max(now, _heatingExpire[s] - 0.35f), _heatingExpire[s],
                        HazardCertainty.AllyOwnedDynamic, member.EntityId, 0x64000000u | (uint)s, dangerWeight: 2.5f, actionId: AidBrulee));
                }
            }

            if ((uint)_burningSlot < 8u)
            {
                var rem = _burningExpire - now;
                if (rem <= 8f && rem >= -0.5f && world.TryGetPartyMember(_burningSlot, out var stackTarget) && !stackTarget.IsDead)
                {
                    var selfForbidden = (uint)selfSlot < 8u && forbiddenForStack.Has(selfSlot);
                    if (selfForbidden)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            stackTarget.PosXZ, 15f, MathF.Max(now, _burningExpire - 0.35f), _burningExpire,
                            HazardCertainty.DeterministicStatic, stackTarget.EntityId, AidCrowdBrulee,
                            dangerWeight: 2.5f, actionId: AidCrowdBrulee));
                    }
                    else if (selfSlot != _burningSlot)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = stackTarget.PosXZ,
                            RadiusYalms = 5.5f,
                            TargetEntityId = stackTarget.EntityId,
                            TargetPartyMask = (~forbiddenForStack) & PartyBitMask.All8,
                            Weight = 4.5f,
                            StartSec = now,
                            EndSec = _burningExpire,
                            IsMandatory = true
                        });
                    }
                }
            }
        }
    }

    /// <summary>
    /// Desert Quicksand circle (23y) plus PaintBomb (stand inside) and HeavenBomb (16y knockback into) baits.
    /// </summary>
    private sealed class QuicksandComponent : EncounterComponent
    {
        private bool _active;
        private Vector2 _centerXZ;
        private float _activationSec;
        private readonly ulong[] _heavenBombIds = new ulong[8];
        private int _heavenBombCount;
        private readonly ulong[] _paintBombIds = new ulong[8];
        private int _paintBombCount;

        public QuicksandComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _centerXZ = Vector2.Zero;
            _activationSec = 0f;
            _heavenBombCount = 0;
            _paintBombCount = 0;
            Array.Clear(_heavenBombIds, 0, _heavenBombIds.Length);
            Array.Clear(_paintBombIds, 0, _paintBombIds.Length);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(TetherDoubleStyle1);
            sink.RegisterOwnedTetherId(TetherDoubleStyle2);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index < 0x1F || mapEffect.Index > 0x23)
                return;

            if (mapEffect.State == 0x00020001u)
            {
                _centerXZ = mapEffect.Index switch
                {
                    0x1F => ArenaCenterXZ,
                    0x20 => new Vector2(100f, 80f),
                    0x21 => new Vector2(100f, 120f),
                    0x22 => new Vector2(120f, 100f),
                    0x23 => new Vector2(80f, 100f),
                    _ => Vector2.Zero
                };
                if (_centerXZ != Vector2.Zero)
                {
                    _active = true;
                    _activationSec = mapEffect.ObservedAtSec + 6f;
                }
            }
            else if (mapEffect.State == 0x00080004u)
            {
                _active = false;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId is not (TetherDoubleStyle1 or TetherDoubleStyle2))
                return;
            var playerId = source.IsPlayer ? source.EntityId : tether.TargetEntityId;
            if (playerId == 0UL)
                return;

            if (tether.TetherId == TetherDoubleStyle1)
                AddUnique(_heavenBombIds, ref _heavenBombCount, playerId);
            else if (tether.TetherId == TetherDoubleStyle2)
                AddUnique(_paintBombIds, ref _paintBombCount, playerId);
        }

        private static void AddUnique(ulong[] arr, ref int count, ulong id)
        {
            for (var i = 0; i < count; i++)
                if (arr[i] == id) return;
            if (count < arr.Length)
                arr[count++] = id;
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (timelineId != TimelineSpawn)
                return;
            if (actor.DataId == OidHeavenBomb)
            {
                _heavenBombCount = 0;
                Array.Clear(_heavenBombIds, 0, _heavenBombIds.Length);
            }
            else if (actor.DataId == OidPaintBomb)
            {
                _paintBombCount = 0;
                Array.Clear(_paintBombIds, 0, _paintBombIds.Length);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var selfId = world.Player.EntityId;
            var selfSlot = world.PlayerSlot;
            var hasHeaven = false;
            var hasPaint = false;
            for (var i = 0; i < _heavenBombCount; i++)
                if (_heavenBombIds[i] == selfId) { hasHeaven = true; break; }
            for (var i = 0; i < _paintBombCount; i++)
                if (_paintBombIds[i] == selfId) { hasPaint = true; break; }

            if (hasPaint)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _centerXZ,
                    RadiusYalms = 20f,
                    TargetPartyMask = (uint)selfSlot < 8u ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                    Weight = 3f,
                    StartSec = world.NowSec,
                    EndSec = _activationSec,
                    IsMandatory = true
                });
            }
            else if (hasHeaven)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = world.Player.PosXZ,
                    DirectionRad = world.Player.FacingRad,
                    DistanceYalms = 16f,
                    StartSec = world.NowSec,
                    EndSec = _activationSec,
                    IsRadial = false,
                    ImmuneCanNegate = false,
                    TargetPartyMask = (uint)selfSlot < 8u ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8
                });
            }
            else
            {
                // Untethered players must ALWAYS stay out of the instant-death quicksand.
                sink.SubmitHazard(HazardSpec.Circle(
                    _centerXZ, 23f, world.NowSec, _activationSec,
                    id: 0x65000001u, dangerWeight: 2.5f, actionId: 0u));
            }
        }
    }

    /// <summary>
    /// Sugar Riot adds phase priority list, Huffy Cat stack enrage warning, and Jabberwock Manxome Windersnatch tankbuster.
    /// </summary>
    private sealed class AddPhaseComponent : EncounterComponent
    {
        private static readonly Vector2 FeatherRayNW = new(90f, 95f);
        private static readonly Vector2 FeatherRayNE = new(110f, 95f);
        private static readonly Vector2 FeatherRaySW = new(90f, 105f);
        private static readonly Vector2 FeatherRaySE = new(110f, 105f);

        private int _countMu;
        private int _countYan;
        private int _countFeatherRay;
        private int _countJabberwock;
        private int _countGimmeCat;
        private int _phase = 1;
        private ulong _manxomeTargetId;
        private float _manxomeEndSec;

        public AddPhaseComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _countMu = 0;
            _countYan = 0;
            _countFeatherRay = 0;
            _countJabberwock = 0;
            _countGimmeCat = 0;
            _phase = 1;
            _manxomeTargetId = 0UL;
            _manxomeEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconManxomeWindersnatch);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidSoulSugar)
                Reset();
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (timelineId != TimelineSpawn)
                return;

            switch (actor.DataId)
            {
                case OidMu: _countMu++; break;
                case OidYan: _countYan++; break;
                case OidJabberwock: _countJabberwock++; break;
                case OidFeatherRay: _countFeatherRay++; break;
                case OidGimmeCat: _countGimmeCat++; break;
                default: return;
            }

            var total = _countMu + _countYan + _countJabberwock + _countFeatherRay + _countGimmeCat;
            if (total == 8) _phase = 2;
            else if (total == 11) _phase = 3;
            else if (total == 18) _phase = 4;
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconManxomeWindersnatch)
            {
                _manxomeTargetId = targetEntityId;
                _manxomeEndSec = nowSec + 5f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidManxomeWindersnatch)
                _manxomeTargetId = 0UL;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_manxomeTargetId != 0UL && world.NowSec > _manxomeEndSec + 1.0f)
                _manxomeTargetId = 0UL;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var maxCatStacks = 0;

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.IsDead || !actor.IsTargetable || !actor.IsHostile)
                    continue;

                var prio = actor.DataId switch
                {
                    OidJabberwock => _phase == 3 ? 6 : (_phase == 4 ? 1 : 0),
                    OidGimmeCat => _phase <= 2 ? 12 : (_phase == 3 ? 7 : 2),
                    OidFeatherRay when Vector2.DistanceSquared(actor.PosXZ, FeatherRayNW) < 1f => 10,
                    OidFeatherRay when Vector2.DistanceSquared(actor.PosXZ, FeatherRayNE) < 1f => 9,
                    OidFeatherRay when Vector2.DistanceSquared(actor.PosXZ, FeatherRaySW) < 1f => 5,
                    OidFeatherRay when Vector2.DistanceSquared(actor.PosXZ, FeatherRaySE) < 1f => 4,
                    OidMu => _phase == 1 ? 14 : (_phase == 2 || _phase == 3 ? 11 : 3),
                    OidYan => _phase <= 2 ? 13 : (_phase == 3 ? 8 : 0),
                    OidBoss => 15,
                    _ => -1
                };

                if (prio >= 0)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = actor.EntityId,
                        DataId = actor.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = prio,
                        ReasonCode = "m6s_add_priority"
                    });
                }

                if (actor.DataId == OidGimmeCat && world.TryGetStatus(actor.EntityId, SidHuffyCat, out var status))
                {
                    var stacks = status.Stacks > 0 ? status.Stacks : status.ExtraParam;
                    if (stacks > maxCatStacks)
                        maxCatStacks = stacks;
                }
            }

            if (maxCatStacks > 0)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = SidHuffyCat,
                    TriggerAtSec = world.NowSec + 2f,
                    Severity = maxCatStacks >= 2 ? (byte)5 : (byte)3,
                    HintCode = "huffy_cat_stacks"
                });
            }

            if (_manxomeTargetId != 0UL)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    TargetEntityId = _manxomeTargetId,
                    ActionOrStatusId = AidManxomeWindersnatch,
                    TriggerAtSec = _manxomeEndSec,
                    Severity = 5,
                    HintCode = "manxome_windersnatch"
                });
            }
        }
    }

    /// <summary>
    /// Dynamic river and lava bridge arena cutouts (using ArenaBoundsSpec.CustomMultiDiff) and river warning hazards.
    /// </summary>
    private sealed class ArenaChangesComponent : EncounterComponent
    {
        private readonly ArenaCutout[] _riverCutouts;
        private readonly ArenaCutout[] _riverAndLavaCutouts;
        private bool _riverWarning;
        private bool _riverSafeOnly;
        private float _warningEndSec;
        private bool _lavaWarning;

        public ArenaChangesComponent(EncounterModule module) : base(module)
        {
            // Bridge cutouts derived from BMR M06SSugarRiot combinedLava quads
            var bridgeWest = RectFromQuad(
                new Vector2(92.707f, 99.682f), new Vector2(88.088f, 101.596f),
                new Vector2(90.448f, 107.294f), new Vector2(95.068f, 105.382f));
            var bridgeEast = RectFromQuad(
                new Vector2(103.371f, 106.475f), new Vector2(107.338f, 109.518f),
                new Vector2(111.093f, 104.625f), new Vector2(107.127f, 101.58f));
            var bridgeNorth = RectFromQuad(
                new Vector2(103.923f, 93.843f), new Vector2(104.574f, 88.886f),
                new Vector2(98.459f, 88.081f), new Vector2(97.804f, 93.038f));

            // River channel cutouts approximating BMR SugarRiotSharedBounds polygons (8 rects <= 16 budget)
            var northSeg = RectFromQuad(
                new Vector2(100.628f, 79.853f), new Vector2(107.374f, 79.919f),
                new Vector2(104.574f, 88.886f), new Vector2(98.459f, 88.081f));
            var midNorth = RectFromQuad(
                new Vector2(97.804f, 93.038f), new Vector2(103.923f, 93.843f),
                new Vector2(104.1f, 98.5f), new Vector2(97.2f, 96.2f));
            var midSouthWest = RectFromQuad(
                new Vector2(92.707f, 99.682f), new Vector2(97.2f, 96.2f),
                new Vector2(99.5f, 104.7f), new Vector2(95.068f, 105.382f));
            var midSouthEast = RectFromQuad(
                new Vector2(99.5f, 104.7f), new Vector2(104.1f, 98.5f),
                new Vector2(107.127f, 101.58f), new Vector2(103.371f, 106.475f));
            var eastSeg = RectFromQuad(
                new Vector2(107.338f, 109.518f), new Vector2(111.093f, 104.625f),
                new Vector2(120.058f, 109.184f), new Vector2(120.179f, 115.591f));
            var westSeg = RectFromQuad(
                new Vector2(88.088f, 101.596f), new Vector2(90.448f, 107.294f),
                new Vector2(79.868f, 115.074f), new Vector2(79.834f, 106.498f));

            _riverCutouts = [northSeg, midNorth, midSouthWest, midSouthEast, eastSeg, westSeg];
            _riverAndLavaCutouts = [northSeg, midNorth, midSouthWest, midSouthEast, eastSeg, westSeg, bridgeWest, bridgeEast, bridgeNorth];
        }

        public override void Reset()
        {
            _riverWarning = false;
            _riverSafeOnly = false;
            _warningEndSec = 0f;
            _lavaWarning = false;
            if (Module is M6sEncounterScript script)
            {
                script.ClearArenaModifierSynced(ModIdRiver);
                script.ClearArenaModifierSynced(ModIdRiverAndLava);
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index == 0x04)
            {
                switch (mapEffect.State)
                {
                    case 0x00800040u:
                        _riverWarning = true;
                        _riverSafeOnly = false;
                        _warningEndSec = mapEffect.ObservedAtSec + 7.1f;
                        break;
                    case 0x02000100u:
                        _lavaWarning = true;
                        _warningEndSec = mapEffect.ObservedAtSec + 7.1f;
                        break;
                    case 0x00200010u:
                        if (Module is M6sEncounterScript riverScript)
                        {
                            var bounds = ArenaBoundsSpec.CustomMultiDiff(
                                ArenaCenterXZ, ArenaHalfExtentYalms, ArenaHalfExtentYalms, _riverCutouts);
                            riverScript.SetArenaModifierSynced(ModIdRiver, ModPrioRiver, ArenaModifierOp.ReplaceOuter, in bounds);
                        }
                        _riverWarning = false;
                        _lavaWarning = false;
                        break;
                }
            }
            else if (mapEffect.Index == 0x05)
            {
                if (mapEffect.State == 0x00020001u)
                {
                    if (Module is M6sEncounterScript lavaScript)
                    {
                        var bounds = ArenaBoundsSpec.CustomMultiDiff(
                            ArenaCenterXZ, ArenaHalfExtentYalms, ArenaHalfExtentYalms, _riverAndLavaCutouts);
                        lavaScript.SetArenaModifierSynced(ModIdRiverAndLava, ModPrioRiverAndLava, ArenaModifierOp.ReplaceOuter, in bounds);
                    }
                    _lavaWarning = false;
                }
                else if (mapEffect.State == 0x00080004u)
                {
                    if (Module is M6sEncounterScript clearScript)
                    {
                        clearScript.ClearArenaModifierSynced(ModIdRiver);
                        clearScript.ClearArenaModifierSynced(ModIdRiverAndLava);
                    }
                    _riverWarning = false;
                    _lavaWarning = false;
                    _riverSafeOnly = false;
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDoubleStyle3)
            {
                _riverWarning = true;
                _riverSafeOnly = true;
                _warningEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f) + 4.2f;
            }
            else if (cast.ActionId == AidDoubleStyle5)
            {
                _riverWarning = true;
                _riverSafeOnly = false;
                _warningEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f) + 4.2f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidTasteOfFire or AidTasteOfThunderSpread)
            {
                _riverWarning = false;
                _riverSafeOnly = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if ((_riverWarning || _lavaWarning) && world.NowSec > _warningEndSec + 2.0f)
            {
                _riverWarning = false;
                _lavaWarning = false;
                _riverSafeOnly = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_riverWarning && _riverSafeOnly)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidTasteOfFire,
                    TriggerAtSec = _warningEndSec,
                    Severity = 4,
                    HintCode = "stand_in_river_for_fire_stack"
                });
            }
            else if (_riverWarning && !_riverSafeOnly)
            {
                var start = MathF.Max(world.NowSec, _warningEndSec - 7.1f);
                for (var i = 0; i < _riverCutouts.Length; i++)
                {
                    ref readonly var c = ref _riverCutouts[i];
                    sink.SubmitHazard(HazardSpec.Rect(
                        c.CenterXZ, c.RotationRad, c.HalfLength, c.Radius,
                        start, _warningEndSec, backLengthYalms: c.HalfLength,
                        id: 0x66000000u | (uint)i, dangerWeight: 2f, actionId: 0u));
                }
            }

            if (_lavaWarning)
            {
                var start = MathF.Max(world.NowSec, _warningEndSec - 7.1f);
                for (var i = 6; i < _riverAndLavaCutouts.Length; i++)
                {
                    ref readonly var c = ref _riverAndLavaCutouts[i];
                    sink.SubmitHazard(HazardSpec.Rect(
                        c.CenterXZ, c.RotationRad, c.HalfLength, c.Radius,
                        start, _warningEndSec, backLengthYalms: c.HalfLength,
                        id: 0x66000100u | (uint)i, dangerWeight: 2f, actionId: 0u));
                }
            }
        }
    }

    /// <summary>
    /// Highlightning moving cloud (21y circle), Lightning Storm bridge hints, and Taste of Thunder/Fire.
    /// </summary>
    private sealed class HighlightningAndStormComponent : EncounterComponent
    {
        private bool _cloudActive;
        private bool _hasCloudHazard;
        private Vector2 _cloudOriginXZ;
        private Vector2 _lastCloudPosXZ;
        private float _cloudEndSec;
        private int _cloudCasts;

        private readonly ulong[] _stormTargetIds = new ulong[8];
        private int _stormTargetCount;
        private float _stormEndSec;

        private bool _isFireStack;
        private bool _isThunderSpread;
        private float _tasteEndSec;

        public HighlightningAndStormComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _cloudActive = false;
            _hasCloudHazard = false;
            _cloudOriginXZ = Vector2.Zero;
            _lastCloudPosXZ = Vector2.Zero;
            _cloudEndSec = 0f;
            _cloudCasts = 0;
            _stormTargetCount = 0;
            Array.Clear(_stormTargetIds, 0, _stormTargetIds.Length);
            _stormEndSec = 0f;
            _isFireStack = false;
            _isThunderSpread = false;
            _tasteEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconLightningStorm);
            sink.RegisterOwnedActionId(AidHighlightning);
            sink.RegisterOwnedActionId(AidTasteOfFire);
            sink.RegisterOwnedActionId(AidTasteOfThunderSpread);
            sink.RegisterOwnedActionId(AidLevinDrop);
            sink.RegisterOwnedActionId(AidLevinMerengue);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidTempestPiece)
            {
                _cloudActive = true;
                _hasCloudHazard = true;
                _cloudOriginXZ = actor.PosXZ;
                _cloudEndSec = nowSec + 6.7f;
                _cloudCasts = 0;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDoubleStyle3)
            {
                _isFireStack = true;
                _isThunderSpread = false;
                _tasteEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f) + 4.2f;
            }
            else if (cast.ActionId == AidDoubleStyle5)
            {
                _isFireStack = false;
                _isThunderSpread = true;
                _tasteEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f) + 4.2f;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHighlightning)
            {
                _hasCloudHazard = false;
                _lastCloudPosXZ = caster.PosXZ;
                _cloudEndSec = nowSec + 10.6f;
                if (++_cloudCasts >= 5)
                    _cloudActive = false;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconLightningStorm)
                return;
            var tid = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (tid == 0UL)
                return;
            for (var i = 0; i < _stormTargetCount; i++)
            {
                if (_stormTargetIds[i] == tid)
                {
                    _stormEndSec = nowSec + 9.8f;
                    return;
                }
            }
            if (_stormTargetCount < _stormTargetIds.Length)
                _stormTargetIds[_stormTargetCount++] = tid;
            _stormEndSec = nowSec + 9.8f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidLevinDrop or AidLevinMerengue)
            {
                _stormTargetCount = 0;
                Array.Clear(_stormTargetIds, 0, _stormTargetIds.Length);
            }
            else if (cast.ActionId is AidTasteOfFire or AidTasteOfThunderSpread)
            {
                _isFireStack = false;
                _isThunderSpread = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_cloudActive && !_hasCloudHazard)
            {
                Span<EncounterActor> clouds = stackalloc EncounterActor[2];
                var count = world.FindActorsByDataId(OidTempestPiece, clouds);
                if (count > 0)
                {
                    var delta = clouds[0].PosXZ - _lastCloudPosXZ;
                    if (delta.LengthSquared() > 0.25f)
                    {
                        var deg = (int)(MechanicsMath.FacingFromDirection(delta) / DegToRad);
                        Vector2 next = deg switch
                        {
                            -149 or -150 or -90 => new Vector2(87f, 92f),
                            90 or 146 or 147 => new Vector2(115f, 92f),
                            >= -35 and <= -32 or 28 or 29 => new Vector2(100f, 115f),
                            _ => Vector2.Zero
                        };
                        if (next != Vector2.Zero)
                        {
                            _cloudOriginXZ = next;
                            _hasCloudHazard = true;
                        }
                    }
                }
            }

            if (_stormTargetCount > 0 && world.NowSec > _stormEndSec + 1.5f)
            {
                _stormTargetCount = 0;
                Array.Clear(_stormTargetIds, 0, _stormTargetIds.Length);
            }

            if ((_isFireStack || _isThunderSpread) && world.NowSec > _tasteEndSec + 2.0f)
            {
                _isFireStack = false;
                _isThunderSpread = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_hasCloudHazard)
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    _cloudOriginXZ, 21f, MathF.Max(world.NowSec, _cloudEndSec - 10.6f), _cloudEndSec,
                    id: 0x67000001u, dangerWeight: 2.5f, actionId: AidHighlightning));
            }

            if (_stormTargetCount > 0)
            {
                var stormMask = PartyBitMask.Empty;
                for (var i = 0; i < _stormTargetCount; i++)
                {
                    if (world.TryFindPartySlot(_stormTargetIds[i], out var slot) && (uint)slot < 8u)
                        stormMask = stormMask.With(slot);
                }
                if (!stormMask.IsEmpty)
                {
                    var selfSlot = world.PlayerSlot;
                    var isTarget = (uint)selfSlot < 8u && stormMask.Has(selfSlot);
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Mitigation,
                        ActionOrStatusId = AidLevinDrop,
                        TargetPartyMask = stormMask,
                        TriggerAtSec = _stormEndSec,
                        Severity = 4,
                        HintCode = isTarget ? "lightning_storm_away_from_bridges" : "lightning_storm_stand_on_bridges"
                    });
                }
            }

            if (_isFireStack)
            {
                Span<int> healerIdx = stackalloc int[2];
                Span<PartyPosition> healerPositions = stackalloc PartyPosition[2];
                var healerCount = 0;
                var selfHealerIdx = -1;
                var selfId = world.Player.EntityId;
                var selfSlot = world.PlayerSlot;

                for (var i = 0; i < world.Party.Length && healerCount < 2; i++)
                {
                    ref readonly var p = ref world.Party[i];
                    if (p.IsDead || p.Role != JobRole.Healer)
                        continue;
                    if (p.EntityId == selfId)
                        selfHealerIdx = healerCount;
                    healerIdx[healerCount] = i;
                    healerPositions[healerCount] = p.PartyPosition;
                    healerCount++;
                }

                if (healerCount > 0)
                {
                    var hazStart = MathF.Max(world.NowSec, _tasteEndSec - 0.35f);
                    if (selfHealerIdx >= 0)
                    {
                        if (healerCount == 2)
                        {
                            ref readonly var other = ref world.Party[healerIdx[1 - selfHealerIdx]];
                            sink.SubmitHazard(HazardSpec.Circle(
                                other.PosXZ, 6f, hazStart, _tasteEndSec,
                                HazardCertainty.AllyOwnedDynamic, other.EntityId, AidTasteOfFire ^ unchecked((uint)other.EntityId),
                                dangerWeight: 2.5f, actionId: AidTasteOfFire));
                        }
                    }
                    else if (healerCount == 1)
                    {
                        ref readonly var sole = ref world.Party[healerIdx[0]];
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = sole.PosXZ,
                            RadiusYalms = 5.0f,
                            TargetEntityId = sole.EntityId,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 4.5f,
                            StartSec = world.NowSec,
                            EndSec = _tasteEndSec,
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

                        for (var k = 0; k < healerCount; k++)
                        {
                            ref readonly var anchor = ref world.Party[healerIdx[k]];
                            var anchorSlot = anchor.PartySlot >= 0 ? anchor.PartySlot : healerIdx[k];
                            if ((uint)anchorSlot < 8u && anchorSlot != selfSlot)
                                slotAllowed = slotAllowed.Without(anchorSlot);

                            var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                                PartyGroupingMode.LightParty, healerPositions[..healerCount], k, out var lpMask);
                            if (resolved)
                            {
                                hasGrouping = true;
                                if (selfPosBit != PartyPositionMask.None && (lpMask & selfPosBit) != PartyPositionMask.None)
                                    myGroupIdx = k;
                            }

                            slots[k] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)k,
                                AnchorXZ = anchor.PosXZ,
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
                            ref readonly var other = ref world.Party[healerIdx[1 - myGroupIdx]];
                            sink.SubmitHazard(HazardSpec.Circle(
                                other.PosXZ, 6f, hazStart, _tasteEndSec,
                                HazardCertainty.AllyOwnedDynamic, other.EntityId, AidTasteOfFire ^ unchecked((uint)other.EntityId),
                                dangerWeight: 2.5f, actionId: AidTasteOfFire));
                        }

                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = AidTasteOfFire,
                            StageIndex = 0,
                            Mode = SlotAssignmentMode.RoleBalancedPairStack,
                            SlotCount = (byte)healerCount,
                            Slots = slots,
                            ResolveAtSec = _tasteEndSec,
                            AllowedPartyMask = slotAllowed
                        });
                    }
                }
            }
            else if (_isThunderSpread)
            {
                var selfId = world.Player.EntityId;
                var start = MathF.Max(world.NowSec, _tasteEndSec - 0.35f);
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var p = ref world.Party[i];
                    if (p.IsDead || p.EntityId == selfId)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(
                        p.PosXZ, 6f, start, _tasteEndSec,
                        HazardCertainty.AllyOwnedDynamic, p.EntityId, 0x67000100u | (uint)i, dangerWeight: 2f, actionId: AidTasteOfThunderSpread));
                }
            }
        }
    }

    /// <summary>
    /// Pudding Party (5x 8-man stack), Mousse Drip (4x partner/LP stack + 28 tower positions), and Moussacre (4 closest cones).
    /// </summary>
    private sealed class MousseDripAndPuddingComponent : EncounterComponent
    {
        private ulong _puddingTargetId;
        private float _puddingEndSec;
        private int _puddingCasts;

        private readonly ulong[] _dripStackTargets = new ulong[4];
        private int _dripStackCount;
        private float _dripEndSec;
        private int _dripCasts;

        private readonly Vector2[] _towers = new Vector2[8];
        private int _towerCount;
        private float _towerEndSec;

        private bool _moussacreActive;
        private float _moussacreEndSec;

        public MousseDripAndPuddingComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _puddingTargetId = 0UL;
            _puddingEndSec = 0f;
            _puddingCasts = 0;
            Array.Clear(_dripStackTargets, 0, _dripStackTargets.Length);
            _dripStackCount = 0;
            _dripEndSec = 0f;
            _dripCasts = 0;
            Array.Clear(_towers, 0, _towers.Length);
            _towerCount = 0;
            _towerEndSec = 0f;
            _moussacreActive = false;
            _moussacreEndSec = 0f;
            _moussacreHits = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconPuddingParty);
            sink.RegisterOwnedHeadmarkerId(IconMousseDrip);
            sink.RegisterOwnedActionId(AidPuddingParty);
            sink.RegisterOwnedActionId(AidMousseDrip);
            sink.RegisterOwnedActionId(AidMoussacre);
            sink.RegisterOwnedActionId(AidExplosion);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidPuddingPartyVisual)
            {
                _puddingCasts = 0;
            }
            else if (cast.ActionId == AidMoussacreVisual)
            {
                _moussacreActive = true;
                _moussacreHits = 0;
                _moussacreEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.7f;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconPuddingParty)
            {
                var tid = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                if (tid == 0UL)
                    return;
                _puddingTargetId = tid;
                _puddingEndSec = nowSec + 5.1f;
                _puddingCasts = 0;
            }
            else if (iconId == IconMousseDrip)
            {
                var tid = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                if (tid == 0UL)
                    return;
                if (_dripStackCount == 0)
                    _dripCasts = 0;
                for (var i = 0; i < _dripStackCount; i++)
                {
                    if (_dripStackTargets[i] == tid)
                    {
                        _dripEndSec = nowSec + 5.1f;
                        return;
                    }
                }
                if (_dripStackCount < _dripStackTargets.Length)
                    _dripStackTargets[_dripStackCount++] = tid;
                _dripEndSec = nowSec + 5.1f;
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.State != 0x00020001u || _towerCount >= _towers.Length)
                return;

            var pos = mapEffect.Index switch
            {
                0x45 => new Vector2(83f, 91f),
                0x46 => new Vector2(93f, 89f),
                0x47 => new Vector2(92f, 96f),
                0x48 => new Vector2(83f, 102f),
                0x49 => new Vector2(94f, 84f),
                0x4A => new Vector2(83f, 88f),
                0x4B => new Vector2(90f, 89f),
                0x4C => new Vector2(83f, 95f),
                0x4D => new Vector2(90f, 97.5f),
                0x4E => new Vector2(83f, 104f),
                0x4F => new Vector2(110f, 93f),
                0x50 => new Vector2(117f, 92f),
                0x51 => new Vector2(109f, 97f),
                0x52 => new Vector2(115f, 105f),
                0x53 => new Vector2(110f, 83f),
                0x54 => new Vector2(117f, 85f),
                0x55 => new Vector2(110f, 91f),
                0x56 => new Vector2(117f, 96f),
                0x57 => new Vector2(111f, 100f),
                0x58 => new Vector2(117f, 106f),
                0x59 => new Vector2(100f, 108f),
                0x5A => new Vector2(85f, 114f),
                0x5B => new Vector2(98f, 117f),
                0x5C => new Vector2(112f, 116f),
                0x5D => new Vector2(92f, 110f),
                0x5E => new Vector2(91f, 117f),
                0x5F => new Vector2(107f, 111f),
                0x60 => new Vector2(105f, 117f),
                _ => Vector2.Zero
            };
            if (pos != Vector2.Zero)
            {
                _towers[_towerCount++] = pos;
                _towerEndSec = mapEffect.ObservedAtSec + 19.1f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidPuddingParty:
                    if (++_puddingCasts >= 5)
                        _puddingTargetId = 0UL;
                    break;
                case AidMousseDrip:
                    if (++_dripCasts >= 8)
                    {
                        _dripStackCount = 0;
                        _dripCasts = 0;
                    }
                    break;
                case AidExplosion:
                case AidUnmitigatedExplosion:
                    if (_towerCount > 0)
                    {
                        var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        var bestIdx = 0;
                        var bestDistSq = float.MaxValue;
                        for (var i = 0; i < _towerCount; i++)
                        {
                            var dSq = Vector2.DistanceSquared(_towers[i], pos);
                            if (dSq < bestDistSq)
                            {
                                bestDistSq = dSq;
                                bestIdx = i;
                            }
                        }
                        _towers[bestIdx] = _towers[--_towerCount];
                    }
                    break;
                case AidMoussacre:
                    if (++_moussacreHits >= 4)
                    {
                        _moussacreActive = false;
                        _moussacreHits = 0;
                    }
                    break;
            }
        }

        private int _moussacreHits;

        private static int GetLavaIsland(Vector2 posXZ)
        {
            // Lava phase partitions the arena into 3 disconnected islands:
            // 0 = West (X < 100, Y < 106.5), 1 = East (X >= 100, Y < 106.5), 2 = South (Y >= 106.5).
            if (posXZ.Y >= 106.5f)
                return 2;
            return posXZ.X < 100f ? 0 : 1;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_puddingTargetId != 0UL && world.NowSec > _puddingEndSec + 6.0f)
                _puddingTargetId = 0UL;
            if (_dripStackCount > 0 && world.NowSec > _dripEndSec + 8.0f)
            {
                _dripStackCount = 0;
                _dripCasts = 0;
            }
            if (_towerCount > 0 && world.NowSec > _towerEndSec + 2.0f)
                _towerCount = 0;
            if (_moussacreActive && world.NowSec > _moussacreEndSec + 1.5f)
            {
                _moussacreActive = false;
                _moussacreHits = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            var selfSlot = world.PlayerSlot;

            // 1. Pudding Party: 5-hit 8-man stack (use direct StackOnAlly instead of 1-slot PriorityQueue).
            if (_puddingTargetId != 0UL && world.TryFindActor(_puddingTargetId, out var pTarget) && !pTarget.IsDead)
            {
                if (pTarget.EntityId != selfId)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = pTarget.PosXZ,
                        RadiusYalms = 5.5f,
                        TargetEntityId = pTarget.EntityId,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = _puddingEndSec,
                        IsMandatory = true
                    });
                }
            }

            // 2. Mousse Drip: 2x4 stacks with LP/Role grouping, carrier exclusion, and opposite-stack hazards.
            if (_dripStackCount > 0)
            {
                Span<ulong> validIds = stackalloc ulong[4];
                Span<Vector2> validPos = stackalloc Vector2[4];
                Span<PartyPosition> carrierPositions = stackalloc PartyPosition[4];
                var validCount = 0;
                var selfCarrierIdx = -1;

                for (var i = 0; i < _dripStackCount && validCount < 4; i++)
                {
                    if (!world.TryFindActor(_dripStackTargets[i], out var target) || target.IsDead)
                        continue;
                    if (target.EntityId == selfId)
                        selfCarrierIdx = validCount;
                    validIds[validCount] = target.EntityId;
                    validPos[validCount] = target.PosXZ;
                    carrierPositions[validCount] = target.PartyPosition;
                    validCount++;
                }

                if (validCount > 0)
                {
                    var dripHazStart = MathF.Max(world.NowSec, _dripEndSec - 0.35f);
                    if (selfCarrierIdx >= 0)
                    {
                        for (var k = 0; k < validCount; k++)
                        {
                            if (k == selfCarrierIdx)
                                continue;
                            sink.SubmitHazard(HazardSpec.Circle(
                                validPos[k], 5f, dripHazStart, _dripEndSec,
                                HazardCertainty.DeterministicStatic, validIds[k], AidMousseDrip ^ unchecked((uint)validIds[k]),
                                dangerWeight: 2.5f, actionId: AidMousseDrip));
                        }
                    }
                    else if (validCount == 1)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = validPos[0],
                            RadiusYalms = 4.5f,
                            TargetEntityId = validIds[0],
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 4.5f,
                            StartSec = world.NowSec,
                            EndSec = _dripEndSec,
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
                        byte perSlot = (byte)(validCount == 2 ? 3 : 1);

                        for (var k = 0; k < validCount; k++)
                        {
                            if (world.TryFindPartySlot(validIds[k], out var cSlot) && (uint)cSlot < 8u && cSlot != selfSlot)
                                slotAllowed = slotAllowed.Without(cSlot);

                            var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                                PartyGroupingMode.Auto, carrierPositions[..validCount], k, out var groupMask);
                            if (resolved)
                            {
                                hasGrouping = true;
                                if (selfPosBit != PartyPositionMask.None && (groupMask & selfPosBit) != PartyPositionMask.None)
                                    myGroupIdx = k;
                            }

                            slots[k] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)k,
                                AnchorXZ = validPos[k],
                                CoreRadiusYalms = 4.5f,
                                PairGroupId = (byte)(k + 1),
                                AllowedPositions = resolved ? groupMask : PartyPositionMask.All,
                                IsVitalSlot = true,
                                MinSoakers = perSlot,
                                MaxSoakers = perSlot
                            };
                        }

                        if (hasGrouping && myGroupIdx >= 0)
                        {
                            for (var k = 0; k < validCount; k++)
                            {
                                if (k == myGroupIdx)
                                    continue;
                                sink.SubmitHazard(HazardSpec.Circle(
                                    validPos[k], 5f, dripHazStart, _dripEndSec,
                                    HazardCertainty.DeterministicStatic, validIds[k], AidMousseDrip ^ unchecked((uint)validIds[k]),
                                    dangerWeight: 2.5f, actionId: AidMousseDrip));
                            }
                        }

                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = AidMousseDrip,
                            StageIndex = 0,
                            Mode = SlotAssignmentMode.RoleBalancedPairStack,
                            SlotCount = (byte)validCount,
                            Slots = slots,
                            ResolveAtSec = _dripEndSec,
                            AllowedPartyMask = slotAllowed
                        });
                    }
                }
            }

            // 3. Lava Phase 8 Towers: island-isolated assignment (never assign across lethal lava).
            if (_towerCount > 0 && _towerEndSec - world.NowSec <= 12f)
            {
                var selfIsland = GetLavaIsland(world.Player.PosXZ);
                var sameIslandMask = PartyBitMask.Empty;
                var party = world.Party;
                for (var i = 0; i < party.Length; i++)
                {
                    ref readonly var p = ref party[i];
                    if (p.IsDead)
                        continue;
                    if (GetLavaIsland(p.PosXZ) == selfIsland)
                    {
                        var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                        if ((uint)slot < 8u)
                            sameIslandMask = sameIslandMask.With(slot);
                    }
                }

                var slots = default(SlotCandidateBuffer8);
                byte localCount = 0;
                for (var i = 0; i < _towerCount && localCount < 8; i++)
                {
                    if (GetLavaIsland(_towers[i]) != selfIsland)
                        continue;
                    slots[localCount] = new SlotCandidateSpec
                    {
                        SlotIndex = localCount,
                        AnchorXZ = _towers[i],
                        CoreRadiusYalms = 3f,
                        AllowedPositions = PartyPositionMask.All,
                        ForbiddenPartyMask = ~sameIslandMask,
                        IsVitalSlot = true,
                        MinSoakers = 1,
                        MaxSoakers = 1
                    };
                    localCount++;
                }

                if (localCount > 0)
                {
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidExplosion,
                        StageIndex = (byte)selfIsland,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = localCount,
                        Slots = slots,
                        ResolveAtSec = _towerEndSec,
                        AllowedPartyMask = sameIslandMask,
                        IsSingleSoakerTowerSet = true
                    });
                }
            }

            if (_moussacreActive && world.HasPrimaryBoss)
            {
                var bossPos = world.PrimaryBoss.PosXZ;
                Span<int> indices = stackalloc int[8];
                Span<float> distSq = stackalloc float[8];
                var n = 0;
                for (var i = 0; i < world.Party.Length && n < 8; i++)
                {
                    if (world.Party[i].IsDead)
                        continue;
                    indices[n] = i;
                    distSq[n] = Vector2.DistanceSquared(world.Party[i].PosXZ, bossPos);
                    n++;
                }

                var targets = Math.Min(4, n);
                var halfCone = 22.5f * DegToRad;
                var start = MathF.Max(world.NowSec, _moussacreEndSec - 0.35f);
                for (var i = 0; i < targets; i++)
                {
                    var best = i;
                    for (var j = i + 1; j < n; j++)
                    {
                        if (distSq[j] < distSq[best])
                            best = j;
                    }
                    if (best != i)
                    {
                        (indices[i], indices[best]) = (indices[best], indices[i]);
                        (distSq[i], distSq[best]) = (distSq[best], distSq[i]);
                    }

                    ref readonly var p = ref world.Party[indices[i]];
                    if (p.EntityId == selfId)
                        continue;
                    var facing = MechanicsMath.FacingBetween(bossPos, p.PosXZ);
                    sink.SubmitHazard(HazardSpec.Cone(
                        bossPos, facing, 60f, halfCone,
                        start, _moussacreEndSec,
                        HazardCertainty.AllyOwnedDynamic, p.EntityId, 0x68000000u | (uint)i, dangerWeight: 2f, actionId: AidMoussacre));
                }
            }
        }
    }
}
