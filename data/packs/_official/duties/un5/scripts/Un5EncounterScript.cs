using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Un5;

/// <summary>
/// Full zero-alloc mechanics script for Unreal Shinryu (CFC 1118, Territory 1372).
/// Ported from BossModReborn Dawntrail/Unreal/Un5Shinryu.
/// </summary>
public sealed class Un5EncounterScript : EcsEncounterModule
{
    public const string Key = "un5";
    public const uint MapTerritoryId = 1372u;

    private const uint OidBoss = 0x4DDEu;
    private const uint OidTail = 0x4DDFu;
    private const uint OidCocoon = 0x4DE0u;
    private const uint OidGinryu = 0x4DE1u;
    private const uint OidIcicle = 0x4DE2u;
    private const uint OidHakkinryu = 0x4DE7u;
    private const uint OidMassiveCocoon = 0x4DE8u;
    private const uint OidReiryu = 0x4DE9u;
    private const uint OidPlatform = 0x1EA1A1u;
    private const uint OidWaterPuddle = 0x1E950Du;
    private const uint OidDoomPuddle = 0x1EA7E9u;
    private const uint OidJumpPadWest = 0x1EA7F1u;
    private const uint OidJumpPadEast = 0x1EA7D9u;

    private const uint AidEarthenFury = 50234u;
    private const uint AidEarthenFurySmash = 50282u;
    private const uint AidTidalWave = 50230u;
    private const uint AidHellfire = 50231u;
    private const uint AidJudgmentBolt = 50232u;
    private const uint AidDiamondDust = 50233u;
    private const uint AidAerialBlast = 50235u;
    private const uint AidSuperCyclone = 50280u;
    private const uint AidBurningChains = 50270u;
    private const uint AidTailSlap1 = 50238u;
    private const uint AidTailSlap2 = 50281u;
    private const uint AidLevinboltVisual = 50246u;
    private const uint AidLevinbolt = 50247u;
    private const uint AidHypernovaVisual = 50244u;
    private const uint AidHypernova = 50245u;
    private const uint AidIcicleImpact = 50251u;
    private const uint AidSpikesicle = 50252u;
    private const uint AidIceStormVisual = 50253u;
    private const uint AidIceStorm = 50254u;
    private const uint AidAkhMorn = 50255u;
    private const uint AidAkhRhai = 50257u;
    private const uint AidAkhRhai2 = 50258u;
    private const uint AidEarthBreathAoe = 50249u;
    private const uint AidDragonfistAoe = 50285u;
    private const uint AidGyreCharge = 50271u;
    private const uint AidDragonflight = 50228u;
    private const uint AidDarkMatter = 50243u;
    private const uint AidTouchdownAoe = 50288u;
    private const uint AidMeteorImpact = 50241u;
    private const uint AidMeteorImpact2 = 50283u;
    private const uint AidFireball = 50279u;
    private const uint AidBlazingTrail = 50277u;
    private const uint AidSpikedTail = 50276u;
    private const uint AidDeathSentence = 50278u;
    private const uint AidProtostar = 50240u;
    private const uint AidTailSpit = 50290u;
    private const uint AidTailSpitSmall = 50227u;
    private const uint AidShatter = 50291u;
    private const uint AidAetherialRay = 50292u;
    private const uint AidTeraSlash = 50296u;
    private const uint AidAtomicRay = 50298u;
    private const uint AidWormwail = 50293u;
    private const uint AidBenightingBreath = 50295u;
    private const uint AidIceStormVisualP3 = 50308u;
    private const uint AidLevinboltVisualP3 = 50306u;
    private const uint AidLevinboltAoe = 50309u;
    private const uint AidHypernovaVisualP3 = 50305u;
    private const uint AidTidalWaveEnrage = 50299u;
    private const uint AidJudgmentBoltEnrage = 50301u;
    private const uint AidHellfireEnrage = 50302u;

    private const uint SidParalysis = 17u;
    private const uint SidDoom = 210u;
    private const uint SidBurningChains = 769u;
    private const uint SidThinIce = 911u;

    private const uint IconEarthshaker = 40u;
    private const uint IconCocoonSpread = 57u;
    private const uint IconAtomicRay = 93u;
    private const uint IconBurningChains = 97u;
    private const uint IconTailMarker = 126u;

    private const uint TetherBurningChains = 9u;
    private const uint TetherAkhMorn = 22u;

    private const float QuarterPi = 0.78539816f;
    private const float ThirtyDegRad = 0.52359878f;

    internal const ushort ModIdP1BrokenTiles = 10;
    internal const short ModPrioP1BrokenTiles = 20;
    internal const ushort ModIdP2Platform = 20;
    internal const short ModPrioP2Platform = 30;
    internal const ushort ModIdP3Arena = 30;
    internal const short ModPrioP3Arena = 40;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Un5EncounterScript()
        : base(ArenaBoundsSpec.Rect(Vector2.Zero, 30f, 30f))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(Vector2.Zero, 30f, 30f));

        b.SimpleAoe(AidEarthenFurySmash, HazardShape.Rect, 20f, 10f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidTailSlap1, HazardShape.Rect, 40f, 10f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidTailSlap2, HazardShape.Rect, 40f, 10f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidSpikesicle, HazardShape.Rect, 64.5f, 5f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidDragonfistAoe, HazardShape.Circle, 16f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidGyreCharge, HazardShape.Rect, 100f, 30f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidMeteorImpact, HazardShape.Circle, 10f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidMeteorImpact2, HazardShape.Circle, 10f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidTouchdownAoe, HazardShape.Circle, 14f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidFireball, HazardShape.Circle, 4f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidBlazingTrail, HazardShape.Rect, 15f, 5.5f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidTailSpitSmall, HazardShape.Circle, 5f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidAetherialRay, HazardShape.Rect, 100f, 1.5f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidWormwail, HazardShape.Donut, 50f, 10f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidBenightingBreath, HazardShape.Cone, 50f, QuarterPi, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidLevinboltAoe, HazardShape.Circle, 5f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);

        b.CombatHint(CombatHintKind.TankBuster, actionId: AidTeraSlash, severity: 4, hintCode: "un5_tera_slash");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidDeathSentence, severity: 4, hintCode: "un5_death_sentence");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidSpikedTail, severity: 4, hintCode: "un5_spiked_tail");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEarthenFury, severity: 3, hintCode: "un5_earthen_fury");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidHellfire, severity: 3, hintCode: "un5_hellfire");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidJudgmentBolt, severity: 3, hintCode: "un5_judgment_bolt");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDiamondDust, severity: 3, hintCode: "un5_diamond_dust");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidIceStormVisual, severity: 3, hintCode: "un5_ice_storm");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidIceStormVisualP3, severity: 3, hintCode: "un5_ice_storm_p3");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDarkMatter, severity: 3, hintCode: "un5_dark_matter");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidProtostar, severity: 3, hintCode: "un5_protostar");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidTailSpit, severity: 3, hintCode: "un5_tail_spit");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidTidalWaveEnrage, severity: 5, hintCode: "un5_enrage_tidal");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidJudgmentBoltEnrage, severity: 5, hintCode: "un5_enrage_judgment");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidHellfireEnrage, severity: 5, hintCode: "un5_enrage_hellfire");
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
        // 5 cohesive custom components covering arenas, knockbacks, wings, P1, and P2/P3.
        ActivatePersistentComponent(new Un5ArenaComponent(this));
        ActivatePersistentComponent(new Un5KnockbackComponent(this));
        ActivatePersistentComponent(new Un5WingsComponent(this));
        ActivatePersistentComponent(new Un5P1MechanicsComponent(this));
        ActivatePersistentComponent(new Un5P2P3MechanicsComponent(this));

        // Add priorities (Cocoons, Dragons, Icicles).
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidIcicle], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidCocoon, OidMassiveCocoon], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidGinryu, OidHakkinryu], priority: 11));

        // Built-in Thin Ice (Diamond Dust).
        ActivatePersistentComponent(new ThinIceComponent(this, SidThinIce, slideDistanceYalms: 30f));
    }

    private sealed class Un5ArenaComponent : EncounterComponent
    {
        private const int MaxBrokenTiles = 9;
        private int _arena = -1;
        private bool _p3;
        private bool _touchdown;
        private int _lastBrokenMask;
        private float _phase1StartSec;
        private bool _phase1Started;

        private readonly Un5EncounterScript _script;

        public Un5ArenaComponent(Un5EncounterScript module) : base(module)
        {
            _script = module;
        }

        public override void Reset()
        {
            _arena = -1;
            _p3 = false;
            _touchdown = false;
            _lastBrokenMask = 0;
            _phase1StartSec = 0f;
            _phase1Started = false;
            _script.ClearArenaModifierSynced(ModIdP3Arena);
            _script.ClearArenaModifierSynced(ModIdP2Platform);
            _script.ClearArenaModifierSynced(ModIdP1BrokenTiles);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidShatter);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidEarthenFury && !_phase1Started)
            {
                _phase1Started = true;
                _phase1StartSec = nowSec;
            }
            else if (cast.ActionId == AidDarkMatter)
            {
                _p3 = false;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidShatter)
                _p3 = true;
            else if (cast.ActionId == AidTouchdownAoe)
                _touchdown = true;
        }

        public override void Update(in EncounterWorldView world)
        {
            var bossY = world.HasPrimaryBoss ? world.PrimaryBoss.PositionYalms.Y : -380f;
            var arena = _p3 ? 2 : (_touchdown && bossY >= 0f ? 1 : 0);

            if (arena == 0)
            {
                Span<ArenaCutout> cutouts = stackalloc ArenaCutout[MaxBrokenTiles];
                var brokenCount = 0;
                var brokenMask = 0;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != OidPlatform || a.EventState != 7)
                        continue;
                    var col = Math.Clamp((int)MathF.Round((a.PositionYalms.X + 20f) / 20f), 0, 2);
                    var row = Math.Clamp((int)MathF.Round((a.PositionYalms.Z + 20f) / 20f), 0, 2);
                    var bit = 1 << (row * 3 + col);
                    if ((brokenMask & bit) != 0 || brokenCount >= MaxBrokenTiles)
                        continue;
                    brokenMask |= bit;
                    cutouts[brokenCount++] = ArenaCutout.Rect(new Vector2((col - 1) * 20f, (row - 1) * 20f), 10f, 10f);
                }

                if (arena != _arena || brokenMask != _lastBrokenMask)
                {
                    _arena = arena;
                    _lastBrokenMask = brokenMask;
                    _script.ClearArenaModifierSynced(ModIdP3Arena);
                    _script.ClearArenaModifierSynced(ModIdP2Platform);
                    if (brokenCount > 0)
                    {
                        var bounds = ArenaBoundsSpec.CustomMultiDiff(Vector2.Zero, 30f, 30f, cutouts.Slice(0, brokenCount));
                        _script.SetArenaModifierSynced(ModIdP1BrokenTiles, ModPrioP1BrokenTiles, ArenaModifierOp.ReplaceOuter, in bounds);
                    }
                    else
                    {
                        _script.ClearArenaModifierSynced(ModIdP1BrokenTiles);
                    }
                }
                return;
            }

            if (arena == _arena)
                return;

            _arena = arena;
            _lastBrokenMask = 0;
            _script.ClearArenaModifierSynced(ModIdP1BrokenTiles);
            if (arena == 1)
            {
                _script.ClearArenaModifierSynced(ModIdP3Arena);
                var p2Bounds = ArenaBoundsSpec.Rect(new Vector2(0f, -70f), 30f, 30f);
                _script.SetArenaModifierSynced(ModIdP2Platform, ModPrioP2Platform, ArenaModifierOp.ReplaceOuter, in p2Bounds);
            }
            else
            {
                _script.ClearArenaModifierSynced(ModIdP2Platform);
                var p3Bounds = ArenaBoundsSpec.Rect(Vector2.Zero, 40f, 40f);
                _script.SetArenaModifierSynced(ModIdP3Arena, ModPrioP3Arena, ArenaModifierOp.ReplaceOuter, in p3Bounds);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_arena == 0 && _phase1Started && world.HasPrimaryBoss && world.PrimaryBoss.MaxHp > 0u)
            {
                if (world.NowSec - _phase1StartSec >= 240f)
                {
                    var hpPct = 100f * world.PrimaryBoss.CurrentHp / world.PrimaryBoss.MaxHp;
                    if (hpPct > 45f)
                    {
                        sink.SubmitCombatHint(new CombatHintSpec
                        {
                            Kind = CombatHintKind.Mitigation,
                            SourceEntityId = world.PrimaryBoss.EntityId,
                            ActionOrStatusId = AidDarkMatter,
                            TriggerAtSec = world.NowSec,
                            Severity = 2,
                            HintCode = "un5_push_dark_matter"
                        });
                    }
                }
            }
        }
    }

    private sealed class Un5KnockbackComponent : EncounterComponent
    {
        private struct ActiveKb
        {
            public bool Active;
            public bool IsRadial;
            public Vector2 OriginXZ;
            public float DirectionRad;
            public float Distance;
            public float StartSec;
            public float EndSec;
            public uint ActionId;
        }

        private const int MaxSpikesicles = 3;
        private ActiveKb _tidalWave;
        private ActiveKb _aerialBlast;
        private ActiveKb _superCyclone;
        private ActiveKb _tailSpit;
        private readonly ActiveKb[] _spikesicles = new ActiveKb[MaxSpikesicles];
        private static readonly Vector2 TailSpitSafeSpot = new(
            -6.5f * 0.70710678f,
            -80f - 6.5f * 0.70710678f);

        public Un5KnockbackComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _tidalWave = default;
            _aerialBlast = default;
            _superCyclone = default;
            _tailSpit = default;
            Array.Clear(_spikesicles, 0, _spikesicles.Length);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTidalWave);
            sink.RegisterOwnedActionId(AidAerialBlast);
            sink.RegisterOwnedActionId(AidSuperCyclone);
            sink.RegisterOwnedActionId(AidTailSpit);
            sink.RegisterOwnedActionId(AidSpikesicle);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1f;
            switch (cast.ActionId)
            {
                case AidTidalWave:
                    _tidalWave = MakeKb(false, origin, cast.RotationRad, 35f, nowSec, endSec, AidTidalWave);
                    break;
                case AidAerialBlast:
                    _aerialBlast = MakeKb(true, origin, 0f, 15f, nowSec, endSec, AidAerialBlast);
                    break;
                case AidSuperCyclone:
                    _superCyclone = MakeKb(true, origin, 0f, 5f, nowSec, endSec, AidSuperCyclone);
                    break;
                case AidTailSpit:
                    _tailSpit = MakeKb(true, origin, 0f, 15f, nowSec, endSec, AidTailSpit);
                    break;
                case AidSpikesicle:
                    AddSpikesicle(origin, cast.RotationRad, nowSec, endSec);
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidTidalWave: _tidalWave.Active = false; break;
                case AidAerialBlast: _aerialBlast.Active = false; break;
                case AidSuperCyclone: _superCyclone.Active = false; break;
                case AidTailSpit: _tailSpit.Active = false; break;
                case AidSpikesicle:
                    RemoveSpikesicle(cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            Expire(ref _tidalWave, now);
            Expire(ref _aerialBlast, now);
            Expire(ref _superCyclone, now);
            Expire(ref _tailSpit, now);
            for (var i = 0; i < _spikesicles.Length; i++)
                Expire(ref _spikesicles[i], now);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            EmitKb(in _tidalWave, in world, sink, true, "un5_arms_length_tidal");
            EmitKb(in _aerialBlast, in world, sink, true, "un5_arms_length_aerial");
            EmitKb(in _superCyclone, in world, sink, false, null);
            EmitKb(in _tailSpit, in world, sink, false, null);

            if (_tailSpit.Active)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = TailSpitSafeSpot,
                    RadiusYalms = 1.5f,
                    Weight = 5f,
                    StartSec = _tailSpit.StartSec,
                    EndSec = _tailSpit.EndSec,
                    DeadbandYalms = 0.5f,
                    IsMandatory = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            for (var i = 0; i < _spikesicles.Length; i++)
            {
                ref readonly var sp = ref _spikesicles[i];
                if (!sp.Active)
                    continue;
                if (IsInsideRect(world.Player.PosXZ, sp.OriginXZ, sp.DirectionRad, 64.5f, 5f))
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = sp.OriginXZ,
                        DirectionRad = sp.DirectionRad,
                        DistanceYalms = sp.Distance,
                        StartSec = sp.StartSec,
                        EndSec = sp.EndSec,
                        IsRadial = false,
                        ImmuneCanNegate = true,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                    });
                }
            }
        }

        private static ActiveKb MakeKb(bool isRadial, Vector2 origin, float facing, float dist, float start, float end, uint actionId) => new()
        {
            Active = true,
            IsRadial = isRadial,
            OriginXZ = origin,
            DirectionRad = facing,
            Distance = dist,
            StartSec = start,
            EndSec = end,
            ActionId = actionId
        };

        private void AddSpikesicle(Vector2 origin, float facing, float start, float end)
        {
            var freeIdx = -1;
            for (var i = 0; i < _spikesicles.Length; i++)
            {
                if (_spikesicles[i].Active && Vector2.DistanceSquared(_spikesicles[i].OriginXZ, origin) < 1f)
                {
                    _spikesicles[i] = MakeKb(false, origin, facing, 10f, start, end, AidSpikesicle);
                    return;
                }
                if (!_spikesicles[i].Active && freeIdx < 0)
                    freeIdx = i;
            }
            if (freeIdx >= 0)
                _spikesicles[freeIdx] = MakeKb(false, origin, facing, 10f, start, end, AidSpikesicle);
        }

        private void RemoveSpikesicle(Vector2 origin)
        {
            for (var i = 0; i < _spikesicles.Length; i++)
            {
                if (_spikesicles[i].Active && Vector2.DistanceSquared(_spikesicles[i].OriginXZ, origin) < 4f)
                    _spikesicles[i].Active = false;
            }
        }

        private static void Expire(ref ActiveKb kb, float now)
        {
            if (kb.Active && now > kb.EndSec + 0.5f)
                kb.Active = false;
        }

        private static void EmitKb(in ActiveKb kb, in EncounterWorldView world, IMechanicSink sink, bool hintArmsLength, string? hintCode)
        {
            if (!kb.Active)
                return;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = kb.OriginXZ,
                DirectionRad = kb.DirectionRad,
                DistanceYalms = kb.Distance,
                StartSec = kb.StartSec,
                EndSec = kb.EndSec,
                IsRadial = kb.IsRadial,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });
            if (hintArmsLength && hintCode != null && kb.EndSec - world.NowSec <= 2.5f)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = kb.ActionId,
                    TriggerAtSec = kb.EndSec,
                    Severity = 4,
                    HintCode = hintCode,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }

        private static bool IsInsideRect(Vector2 p, Vector2 origin, float facingRad, float length, float halfWidth)
        {
            var fwd = MechanicsMath.DirectionFromFacing(facingRad);
            var right = new Vector2(-fwd.Y, fwd.X);
            var rel = p - origin;
            var along = Vector2.Dot(rel, fwd);
            var across = MathF.Abs(Vector2.Dot(rel, right));
            return along >= -0.5f && along <= length && across <= halfWidth;
        }
    }

    private sealed class Un5WingsComponent : EncounterComponent
    {
        private const int MaxIcicles = 6;
        private readonly Vector2[] _iciclePos = new Vector2[MaxIcicles];
        private readonly float[] _icicleStart = new float[MaxIcicles];
        private int _icicleCount;

        private bool _levinboltP1;
        private float _levinboltP1End;
        private bool _levinboltP3;
        private float _levinboltP3End;
        private bool _hypernovaP1;
        private float _hypernovaP1End;
        private bool _hypernovaP3;
        private float _hypernovaP3End;
        private bool _iceStormP3;
        private float _iceStormP3End;
        private int _iceStormReq; // 0=none, 1=stay, 2=move
        private float _waterAvoidEnd;
        private float _waterSeekEnd;
        private float _waterStackEnd;

        public Un5WingsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _icicleCount = 0;
            _levinboltP1 = false;
            _levinboltP3 = false;
            _hypernovaP1 = false;
            _hypernovaP3 = false;
            _iceStormP3 = false;
            _iceStormReq = 0;
            _waterAvoidEnd = 0f;
            _waterSeekEnd = 0f;
            _waterStackEnd = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidLevinboltVisual);
            sink.RegisterOwnedActionId(AidLevinbolt);
            sink.RegisterOwnedActionId(AidLevinboltVisualP3);
            sink.RegisterOwnedActionId(AidHypernovaVisual);
            sink.RegisterOwnedActionId(AidHypernova);
            sink.RegisterOwnedActionId(AidHypernovaVisualP3);
            sink.RegisterOwnedActionId(AidIcicleImpact);
            sink.RegisterOwnedActionId(AidIceStorm);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
            switch (cast.ActionId)
            {
                case AidLevinboltVisual:
                    _levinboltP1 = true;
                    _levinboltP1End = end;
                    _waterAvoidEnd = end;
                    break;
                case AidJudgmentBolt:
                    _waterAvoidEnd = end;
                    break;
                case AidHellfire:
                    _waterSeekEnd = end;
                    break;
                case AidHypernovaVisual:
                    _hypernovaP1 = true;
                    _hypernovaP1End = end;
                    _waterStackEnd = end + 0.1f;
                    break;
                case AidIceStormVisualP3:
                    _iceStormP3 = true;
                    _iceStormP3End = end + 0.6f;
                    break;
                case AidHypernovaVisualP3:
                    _hypernovaP3 = true;
                    _hypernovaP3End = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f;
                    _iceStormReq = 1;
                    break;
                case AidLevinboltVisualP3:
                    _levinboltP3 = true;
                    _levinboltP3End = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f;
                    _iceStormReq = 2;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidLevinboltVisual:
                    // Delay clearing slightly so ActionEffect 50247 arriving ~50ms after CastFinished remains covered.
                    if (_levinboltP1)
                        _levinboltP1End = MathF.Min(_levinboltP1End, nowSec + 0.25f);
                    if (_waterAvoidEnd > 0f)
                        _waterAvoidEnd = MathF.Min(_waterAvoidEnd, nowSec + 0.25f);
                    break;
                case AidJudgmentBolt:
                    _waterAvoidEnd = 0f;
                    break;
                case AidHellfire:
                    _waterSeekEnd = 0f;
                    break;
                case AidHypernovaVisual:
                    _hypernovaP1 = false;
                    break;
                case AidHypernovaVisualP3:
                    _hypernovaP3 = false;
                    break;
                case AidLevinboltVisualP3:
                    _levinboltP3 = false;
                    break;
                case AidSpikesicle:
                    RemoveIcicleNear(cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidLevinbolt:
                    _levinboltP1 = false;
                    _waterAvoidEnd = 0f;
                    break;
                case AidHypernova:
                    _hypernovaP1 = false;
                    _waterStackEnd = 0f;
                    break;
                case AidIcicleImpact:
                    if (_icicleCount < MaxIcicles)
                    {
                        var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        _iciclePos[_icicleCount] = pos;
                        _icicleStart[_icicleCount] = nowSec;
                        _icicleCount++;
                    }
                    break;
                case AidIceStorm:
                    _iceStormP3 = false;
                    _iceStormReq = 0;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_levinboltP1 && now > _levinboltP1End + 0.5f) _levinboltP1 = false;
            if (_levinboltP3 && now > _levinboltP3End + 0.5f) _levinboltP3 = false;
            if (_hypernovaP1 && now > _hypernovaP1End + 0.5f) _hypernovaP1 = false;
            if (_hypernovaP3 && now > _hypernovaP3End + 0.5f) _hypernovaP3 = false;
            if (_iceStormP3 && now > _iceStormP3End + 0.5f) { _iceStormP3 = false; _iceStormReq = 0; }
            if (_waterAvoidEnd > 0f && now > _waterAvoidEnd + 0.5f) _waterAvoidEnd = 0f;
            if (_waterSeekEnd > 0f && now > _waterSeekEnd + 0.5f) _waterSeekEnd = 0f;
            if (_waterStackEnd > 0f && now > _waterStackEnd + 0.5f) _waterStackEnd = 0f;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;

            // Icicle impact lingering circles (cleared when Spikesicle finishes).
            for (var i = 0; i < _icicleCount; i++)
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    _iciclePos[i], 6f, _icicleStart[i], now + 4f,
                    HazardCertainty.DeterministicStatic, id: (uint)(AidIcicleImpact + i), actionId: AidIcicleImpact));
            }

            // Levinbolt P1 and P3 spread circles on all party members.
            if (_levinboltP1 || _levinboltP3)
            {
                var end = _levinboltP3 ? _levinboltP3End : _levinboltP1End;
                var idBase = _levinboltP3 ? AidLevinboltVisualP3 : AidLevinboltVisual;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    if (m.IsDead || m.EntityId == 0UL)
                        continue;
                    var isSelf = m.EntityId == world.Player.EntityId;
                    sink.SubmitHazard(HazardSpec.Circle(
                        m.PosXZ, 5f, now, end,
                        isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        m.EntityId, idBase + (uint)i, actionId: idBase));
                }
            }

            // Hypernova P1 stack hint.
            if (_hypernovaP1)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidHypernovaVisual,
                    TriggerAtSec = _hypernovaP1End,
                    Severity = 3,
                    HintCode = "un5_hypernova_stack",
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            // Hypernova P3 stack goal at party centroid.
            if (_hypernovaP3 && world.Party.Length > 0)
            {
                var sum = Vector2.Zero;
                var alive = 0;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    if (!world.Party[i].IsDead)
                    {
                        sum += world.Party[i].PosXZ;
                        alive++;
                    }
                }
                if (alive > 0)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = sum / alive,
                        RadiusYalms = 2f,
                        Weight = 4f,
                        StartSec = now,
                        EndSec = _hypernovaP3End,
                        IsMandatory = true,
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
            }

            // Ice Storm P3 Stay/Move kinematics.
            if (_iceStormP3 && _iceStormReq != 0)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = _iceStormReq == 1 ? KinematicsKind.Acceleration : KinematicsKind.Freezing,
                    OriginXZ = world.Player.PosXZ,
                    StartSec = now,
                    EndSec = _iceStormP3End,
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            // Water Puddles interaction (Levinbolt/JudgmentBolt avoid, Hellfire seek, Hypernova stack center puddle).
            EmitWaterPuddles(in world, sink);
        }

        private void EmitWaterPuddles(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_waterAvoidEnd <= 0f && _waterSeekEnd <= 0f && _waterStackEnd <= 0f)
                return;

            var now = world.NowSec;
            var centerPuddle = Vector2.Zero;
            var hasCenter = false;
            var bestCenterDistSq = float.MaxValue;
            var nearestPuddle = Vector2.Zero;
            var hasNearest = false;
            var bestNearestDistSq = float.MaxValue;

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId != OidWaterPuddle || a.EventState == 7)
                    continue;
                var pos = a.PosXZ;
                if (_waterAvoidEnd > 0f)
                {
                    sink.SubmitHazard(HazardSpec.Circle(pos, 6f, now, _waterAvoidEnd, id: (uint)(OidWaterPuddle + (uint)i), actionId: OidWaterPuddle));
                }
                else
                {
                    var dCenter = pos.LengthSquared();
                    if (dCenter < bestCenterDistSq)
                    {
                        bestCenterDistSq = dCenter;
                        centerPuddle = pos;
                        hasCenter = true;
                    }
                    var dPlayer = Vector2.DistanceSquared(pos, world.Player.PosXZ);
                    if (dPlayer < bestNearestDistSq)
                    {
                        bestNearestDistSq = dPlayer;
                        nearestPuddle = pos;
                        hasNearest = true;
                    }
                }
            }

            if (_waterAvoidEnd <= 0f)
            {
                if (_waterStackEnd > 0f && hasCenter)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = centerPuddle,
                        RadiusYalms = 3.5f,
                        Weight = 4f,
                        StartSec = now,
                        EndSec = _waterStackEnd,
                        IsMandatory = true,
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
                else if (_waterSeekEnd > 0f && hasNearest)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = nearestPuddle,
                        RadiusYalms = 3.5f,
                        Weight = 4f,
                        StartSec = now,
                        EndSec = _waterSeekEnd,
                        IsMandatory = true,
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
            }
        }

        private void RemoveIcicleNear(Vector2 pos)
        {
            for (var i = 0; i < _icicleCount; i++)
            {
                if (Vector2.DistanceSquared(_iciclePos[i], pos) < 4f)
                {
                    _icicleCount--;
                    _iciclePos[i] = _iciclePos[_icicleCount];
                    _icicleStart[i] = _icicleStart[_icicleCount];
                    return;
                }
            }
        }
    }

    private sealed class Un5P1MechanicsComponent : EncounterComponent
    {
        private const int MaxAkhRhai = 16;
        private readonly Vector2[] _akhRhaiPos = new Vector2[MaxAkhRhai];
        private readonly float[] _akhRhaiEnd = new float[MaxAkhRhai];
        private int _akhRhaiCount;

        private bool _akhRhaiBaitActive;
        private float _akhRhaiBaitEnd;
        private ulong _akhMornTargetId;

        private ulong _tailTargetId;
        private float _tailSnapshotEnd;

        private ulong _earthshaker0;
        private ulong _earthshaker1;
        private float _earthshakerEnd;

        private bool _dragonflightActive;
        private float _dragonflightEnd;

        private const int MaxChainPairs = 4;
        private const float MaxChainDurationSec = 15f;
        private readonly ulong[] _chainA = new ulong[MaxChainPairs];
        private readonly ulong[] _chainB = new ulong[MaxChainPairs];
        private readonly float[] _chainEnd = new float[MaxChainPairs];
        private int _chainCount;

        private int _tailMarkerCount;
        private bool _akhMornTetherSeen;
        private ulong _akhMornTetherSource;
        private ulong _akhMornTetherTarget;
        private float _akhMornTetherEnd;

        public Un5P1MechanicsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _akhRhaiCount = 0;
            _akhRhaiBaitActive = false;
            _akhMornTargetId = 0UL;
            _tailTargetId = 0UL;
            _tailMarkerCount = 0;
            _earthshaker0 = 0UL;
            _earthshaker1 = 0UL;
            _dragonflightActive = false;
            _chainCount = 0;
            Array.Clear(_chainEnd, 0, _chainEnd.Length);
            _akhMornTetherSeen = false;
            _akhMornTetherEnd = 0f;
            _akhMornTetherSource = 0UL;
            _akhMornTetherTarget = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBurningChains);
            sink.RegisterOwnedActionId(AidAkhMorn);
            sink.RegisterOwnedActionId(AidAkhRhai);
            sink.RegisterOwnedActionId(AidAkhRhai2);
            sink.RegisterOwnedActionId(AidEarthBreathAoe);
            sink.RegisterOwnedActionId(AidDragonflight);
            sink.RegisterOwnedHeadmarkerId(IconEarthshaker);
            sink.RegisterOwnedHeadmarkerId(IconBurningChains);
            sink.RegisterOwnedHeadmarkerId(IconTailMarker);
            sink.RegisterOwnedTetherId(TetherBurningChains);
            sink.RegisterOwnedTetherId(TetherAkhMorn);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidTail)
                _tailTargetId = 0UL;
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var resolvedTargetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            if (iconId == IconTailMarker)
            {
                if (_tailTargetId != resolvedTargetId)
                    _tailMarkerCount++;
                _tailTargetId = resolvedTargetId;
                _tailSnapshotEnd = nowSec + 9f;
            }
            else if (iconId == IconEarthshaker)
            {
                if (_earthshaker0 == 0UL || _earthshaker0 == resolvedTargetId)
                    _earthshaker0 = resolvedTargetId;
                else
                    _earthshaker1 = resolvedTargetId;
                _earthshakerEnd = nowSec + 5.6f;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherBurningChains)
            {
                for (var i = 0; i < _chainCount; i++)
                {
                    if ((_chainA[i] == source.EntityId && _chainB[i] == tether.TargetEntityId) ||
                        (_chainA[i] == tether.TargetEntityId && _chainB[i] == source.EntityId))
                    {
                        _chainEnd[i] = nowSec + MaxChainDurationSec;
                        return;
                    }
                }
                if (_chainCount < MaxChainPairs)
                {
                    _chainA[_chainCount] = source.EntityId;
                    _chainB[_chainCount] = tether.TargetEntityId;
                    _chainEnd[_chainCount] = nowSec + MaxChainDurationSec;
                    _chainCount++;
                }
            }
            else if (tether.TetherId == TetherAkhMorn)
            {
                _akhMornTetherSeen = true;
                _akhMornTetherSource = source.EntityId;
                _akhMornTetherTarget = tether.TargetEntityId;
                _akhMornTetherEnd = nowSec + 6f;
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if ((tether.TetherId == 0u || tether.TetherId == TetherAkhMorn) && _akhMornTetherSeen)
            {
                var direct = source.EntityId == _akhMornTetherSource
                    && (tether.TargetEntityId == 0UL || tether.TargetEntityId == _akhMornTetherTarget);
                var reverse = source.EntityId == _akhMornTetherTarget
                    && (tether.TargetEntityId == 0UL || tether.TargetEntityId == _akhMornTetherSource);
                if (direct || reverse)
                    _akhMornTetherSeen = false;
            }
            if (tether.TetherId != 0u && tether.TetherId != TetherBurningChains)
                return;
            for (var i = _chainCount - 1; i >= 0; i--)
            {
                var directMatch = _chainA[i] == source.EntityId
                    && (tether.TargetEntityId == 0UL || _chainB[i] == tether.TargetEntityId);
                var reverseMatch = _chainB[i] == source.EntityId
                    && (tether.TargetEntityId == 0UL || _chainA[i] == tether.TargetEntityId);
                if (!directMatch && !reverseMatch)
                    continue;
                RemoveChainAt(i);
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidBurningChains)
                return;
            for (var i = _chainCount - 1; i >= 0; i--)
            {
                if (_chainA[i] == actor.EntityId || _chainB[i] == actor.EntityId)
                    RemoveChainAt(i);
            }
        }

        private void RemoveChainAt(int idx)
        {
            _chainCount--;
            _chainA[idx] = _chainA[_chainCount];
            _chainB[idx] = _chainB[_chainCount];
            _chainEnd[idx] = _chainEnd[_chainCount];
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAkhMorn)
            {
                _akhMornTargetId = cast.TargetEntityId;
                _akhRhaiBaitActive = true;
                _akhRhaiBaitEnd = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f) + 2.1f;
                _akhMornTetherSeen = false;
            }
            else if (cast.ActionId == AidDragonflight)
            {
                _dragonflightActive = true;
                _dragonflightEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 30f;
            }
            else if (cast.ActionId is AidTailSlap1 or AidTailSlap2)
            {
                _tailTargetId = 0UL;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDragonflight)
                _dragonflightActive = false;
            else if (cast.ActionId == AidAkhMorn)
                _akhMornTetherSeen = false;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAkhRhai || cast.ActionId == AidAkhRhai2)
            {
                if (cast.ActionId == AidAkhRhai)
                    _akhRhaiBaitActive = false;
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var end = nowSec + 1.1f;
                for (var i = 0; i < _akhRhaiCount; i++)
                {
                    if (Vector2.DistanceSquared(_akhRhaiPos[i], pos) < 0.25f)
                    {
                        _akhRhaiEnd[i] = end;
                        return;
                    }
                }
                if (_akhRhaiCount < MaxAkhRhai)
                {
                    _akhRhaiPos[_akhRhaiCount] = pos;
                    _akhRhaiEnd[_akhRhaiCount] = end;
                    _akhRhaiCount++;
                }
            }
            else if (cast.ActionId == AidEarthBreathAoe)
            {
                _earthshaker0 = 0UL;
                _earthshaker1 = 0UL;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = _akhRhaiCount - 1; i >= 0; i--)
            {
                if (now > _akhRhaiEnd[i])
                {
                    _akhRhaiCount--;
                    _akhRhaiPos[i] = _akhRhaiPos[_akhRhaiCount];
                    _akhRhaiEnd[i] = _akhRhaiEnd[_akhRhaiCount];
                }
            }
            for (var i = _chainCount - 1; i >= 0; i--)
            {
                if (now > _chainEnd[i])
                    RemoveChainAt(i);
            }
            if (_akhMornTetherSeen && now > _akhMornTetherEnd) _akhMornTetherSeen = false;
            if (_akhRhaiBaitActive && now > _akhRhaiBaitEnd + 1f) _akhRhaiBaitActive = false;
            if (_tailTargetId != 0UL && now > _tailSnapshotEnd) _tailTargetId = 0UL;
            if ((_earthshaker0 != 0UL || _earthshaker1 != 0UL) && now > _earthshakerEnd + 0.5f)
            {
                _earthshaker0 = 0UL;
                _earthshaker1 = 0UL;
            }
            if (_dragonflightActive && now > _dragonflightEnd + 1f) _dragonflightActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;

            // Burning Chains stretch tether (15y).
            for (var i = 0; i < _chainCount; i++)
            {
                ulong partner = 0UL;
                if (_chainA[i] == world.Player.EntityId) partner = _chainB[i];
                else if (_chainB[i] == world.Player.EntityId) partner = _chainA[i];
                if (partner != 0UL && world.TryFindActor(partner, out var pa))
                {
                    sink.SubmitCoupledBand(new CoupledBandSpec
                    {
                        RuleId = AidBurningChains + (uint)i,
                        Kind = CoupledBandKind.PairDistanceBand,
                        PartnerEntityId = partner,
                        AnchorXZ = pa.PosXZ,
                        MinDistanceYalms = 15f,
                        MaxDistanceYalms = 0f,
                        StartSec = now,
                        EndSec = MathF.Min(_chainEnd[i], now + 2f),
                        Weight = 4f
                    });
                }
            }

            if (world.HasStatus(world.Player.EntityId, SidBurningChains))
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    TargetEntityId = world.Player.EntityId,
                    ActionOrStatusId = SidBurningChains,
                    TriggerAtSec = now,
                    Severity = 3,
                    HintCode = "un5_break_chains"
                });
            }

            if (_akhMornTetherSeen)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    ActionOrStatusId = AidAkhMorn,
                    TriggerAtSec = now,
                    Severity = 4,
                    HintCode = "un5_akh_morn_tether"
                });
            }

            // Akh Rhai bait spreads (non-tanks) and lingering puddles.
            if (_akhRhaiBaitActive)
            {
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    if (m.IsDead || m.Role == JobRole.Tank || m.EntityId == _akhMornTargetId)
                        continue;
                    var isSelf = m.EntityId == world.Player.EntityId;
                    sink.SubmitHazard(HazardSpec.Circle(
                        m.PosXZ, 4f, now, _akhRhaiBaitEnd,
                        isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        m.EntityId, AidAkhRhai + (uint)i, actionId: AidAkhRhai));
                }
            }
            for (var i = 0; i < _akhRhaiCount; i++)
            {
                sink.SubmitHazard(HazardSpec.Circle(_akhRhaiPos[i], 4f, now, _akhRhaiEnd[i], id: AidAkhRhai2 + (uint)i, actionId: AidAkhRhai2));
            }

            // Earth Breath cones from boss toward Earthshaker icon targets.
            if ((_earthshaker0 != 0UL || _earthshaker1 != 0UL) && world.HasPrimaryBoss)
            {
                var bossPos = world.PrimaryBoss.PosXZ;
                EmitEarthshakerCone(in world, sink, bossPos, _earthshaker0, 0u, now);
                EmitEarthshakerCone(in world, sink, bossPos, _earthshaker1, 1u, now);
            }

            // Tail Marker sequential corner drop tile (SW -> NW -> NE relative to boss facing).
            if (_tailTargetId != 0UL && now <= _tailSnapshotEnd && world.HasPrimaryBoss)
            {
                var toBoss = world.PrimaryBoss.PosXZ;
                if (toBoss.LengthSquared() >= 100f && world.TryFindActor(_tailTargetId, out var target))
                {
                    var fwd = Vector2.Normalize(toBoss);
                    var right = new Vector2(-fwd.Y, fwd.X);
                    var (f, r) = _tailMarkerCount switch
                    {
                        1 => (-20f, 20f),
                        2 => (-20f, -20f),
                        _ => (20f, -20f)
                    };
                    var tile = fwd * f + right * r;
                    if (_tailTargetId == world.Player.EntityId)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = tile,
                            RadiusYalms = 6f,
                            Weight = 4f,
                            StartSec = now,
                            EndSec = _tailSnapshotEnd,
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        sink.SubmitHazard(HazardSpec.Rect(tile, 0f, 10f, 10f, now, _tailSnapshotEnd, backLengthYalms: 10f, id: IconTailMarker, actionId: AidTailSlap1));
                    }
                }
            }

            // Dragonflight: forbid attacking Reiryu adds and emit heal check.
            if (_dragonflightActive)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != OidReiryu || a.IsDead)
                        continue;
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        DataId = OidReiryu,
                        Kind = PriorityTargetKind.Forbidden,
                        Priority = -100,
                        ReasonCode = "un5_reiryu_heal_only"
                    });
                }
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.HealCheck,
                    ActionOrStatusId = AidDragonflight,
                    TriggerAtSec = _dragonflightEnd,
                    Severity = 4,
                    HintCode = "un5_dragonflight_heal_adds",
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            // Paralysis cleanse hints.
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var m = ref world.Party[i];
                if (!m.IsDead && world.HasStatus(m.EntityId, SidParalysis))
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Cleanse,
                        TargetEntityId = m.EntityId,
                        ActionOrStatusId = SidParalysis,
                        TriggerAtSec = now,
                        Severity = 3,
                        HintCode = "un5_cleanse_paralysis",
                        TargetPartyMask = PartyBitMask.FromSlot(m.PartySlot >= 0 ? m.PartySlot : i)
                    });
                }
            }
        }

        private void EmitEarthshakerCone(in EncounterWorldView world, IMechanicSink sink, Vector2 bossPos, ulong targetId, uint idx, float now)
        {
            if (targetId == 0UL || !world.TryFindActor(targetId, out var t))
                return;
            var facing = MechanicsMath.FacingBetween(bossPos, t.PosXZ);
            var isSelf = targetId == world.Player.EntityId;
            sink.SubmitHazard(HazardSpec.Cone(
                bossPos, facing, 80f, ThirtyDegRad, now, _earthshakerEnd,
                isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                targetId, AidEarthBreathAoe + idx, actionId: AidEarthBreathAoe));
        }
    }

    private sealed class Un5P2P3MechanicsComponent : EncounterComponent
    {
        private static readonly Vector2 TouchdownSpotXZ = new(0f, -28f);
        private static readonly Vector2 BackSpotXZ = new(2f, -8f);
        private const int MaxSpreads = 8;
        private const int MaxStacks = 4;
        private const int MaxPads = 4;

        private bool _touchdownDone;
        private readonly ulong[] _cocoonTargets = new ulong[MaxSpreads];
        private readonly float[] _cocoonEnd = new float[MaxSpreads];
        private int _cocoonCount;

        private readonly ulong[] _atomicTargets = new ulong[MaxStacks];
        private readonly float[] _atomicEnd = new float[MaxStacks];
        private int _atomicCount;

        private readonly ulong[] _activePads = new ulong[MaxPads];
        private int _activePadCount;
        private bool _wormwailActive;

        public Un5P2P3MechanicsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _touchdownDone = false;
            _cocoonCount = 0;
            _atomicCount = 0;
            _activePadCount = 0;
            _wormwailActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAtomicRay);
            sink.RegisterOwnedHeadmarkerId(IconCocoonSpread);
            sink.RegisterOwnedHeadmarkerId(IconAtomicRay);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidMeteorImpact2)
                _cocoonCount = 0;
            else if (cast.ActionId == AidWormwail)
                _wormwailActive = true;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidWormwail)
                _wormwailActive = false;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidTouchdownAoe)
                _touchdownDone = true;
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var resolvedTargetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            if (iconId == IconCocoonSpread && _cocoonCount < MaxSpreads)
            {
                _cocoonTargets[_cocoonCount] = resolvedTargetId;
                _cocoonEnd[_cocoonCount] = nowSec + 8f;
                _cocoonCount++;
            }
            else if (iconId == IconAtomicRay && _atomicCount < MaxStacks)
            {
                _atomicTargets[_atomicCount] = resolvedTargetId;
                _atomicEnd[_atomicCount] = nowSec + 5.7f;
                _atomicCount++;
            }
        }

        public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
        {
            if (actor.DataId != OidJumpPadWest && actor.DataId != OidJumpPadEast)
                return;
            var state = ((uint)param1 << 16) | param2;
            if (state == 0x00040008u)
            {
                for (var i = 0; i < _activePadCount; i++)
                {
                    if (_activePads[i] == actor.EntityId)
                        return;
                }
                if (_activePadCount < MaxPads)
                    _activePads[_activePadCount++] = actor.EntityId;
            }
            else if (state == 0x00010002u)
            {
                for (var i = 0; i < _activePadCount; i++)
                {
                    if (_activePads[i] == actor.EntityId)
                    {
                        _activePadCount--;
                        _activePads[i] = _activePads[_activePadCount];
                        return;
                    }
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = _cocoonCount - 1; i >= 0; i--)
            {
                if (now > _cocoonEnd[i])
                {
                    _cocoonCount--;
                    _cocoonTargets[i] = _cocoonTargets[_cocoonCount];
                    _cocoonEnd[i] = _cocoonEnd[_cocoonCount];
                }
            }
            for (var i = _atomicCount - 1; i >= 0; i--)
            {
                if (now > _atomicEnd[i] + 1f)
                {
                    _atomicCount--;
                    _atomicTargets[i] = _atomicTargets[_atomicCount];
                    _atomicEnd[i] = _atomicEnd[_atomicCount];
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;

            // Touchdown safe north edge spot before P2 starts.
            if (!_touchdownDone && world.HasPrimaryBoss && world.PrimaryBoss.PositionYalms.Y < 0f && world.PrimaryBoss.MaxHp > 0u)
            {
                var hpPct = 100f * world.PrimaryBoss.CurrentHp / world.PrimaryBoss.MaxHp;
                if (hpPct <= 45f)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = TouchdownSpotXZ,
                        RadiusYalms = 2f,
                        Weight = 4f,
                        StartSec = now,
                        EndSec = now + 5f,
                        IsMandatory = true,
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
            }

            // Cocoon Spread circles (5 targets, 5y).
            for (var i = 0; i < _cocoonCount; i++)
            {
                if (world.TryFindActor(_cocoonTargets[i], out var t))
                {
                    var isSelf = t.EntityId == world.Player.EntityId;
                    sink.SubmitHazard(HazardSpec.Circle(
                        t.PosXZ, 5f, now, _cocoonEnd[i],
                        isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        t.EntityId, IconCocoonSpread + (uint)i, actionId: AidMeteorImpact));
                }
            }

            // Atomic Ray 2-player partner stacks (Icon 93, 6y, 4x2 pairs).
            Span<ulong> atomicIds = stackalloc ulong[4];
            Span<Vector2> atomicPos = stackalloc Vector2[4];
            Span<PartyPosition> atomicPartyPos = stackalloc PartyPosition[4];
            Span<int> atomicSlots = stackalloc int[4];
            Span<float> atomicEnd = stackalloc float[4];
            var atomicValidCount = 0;
            var selfAtomicIdx = -1;
            var selfId = world.Player.EntityId;
            var selfSlot = world.PlayerSlot;

            for (var i = 0; i < _atomicCount && atomicValidCount < 4; i++)
            {
                if (!world.TryFindActor(_atomicTargets[i], out var t) || t.IsDead)
                    continue;
                if (t.EntityId == selfId)
                    selfAtomicIdx = atomicValidCount;
                atomicIds[atomicValidCount] = t.EntityId;
                atomicPos[atomicValidCount] = t.PosXZ;
                atomicPartyPos[atomicValidCount] = t.PartyPosition;
                atomicSlots[atomicValidCount] = world.TryFindPartySlot(t.EntityId, out var cSlot) ? cSlot : -1;
                atomicEnd[atomicValidCount] = _atomicEnd[i];
                atomicValidCount++;
            }

            if (atomicValidCount > 0)
            {
                if (selfAtomicIdx >= 0)
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.PersonalDamage,
                        TargetEntityId = selfId,
                        TargetPartyMask = PartyBitMask.All8,
                        ActionOrStatusId = AidAtomicRay,
                        TriggerAtSec = MathF.Max(now, atomicEnd[selfAtomicIdx]),
                        Severity = 3,
                        HintCode = "stack_soak"
                    });
                    for (var c = 0; c < atomicValidCount; c++)
                    {
                        if (c == selfAtomicIdx)
                            continue;
                        var hazStart = MathF.Max(now, atomicEnd[c] - 0.35f);
                        sink.SubmitHazard(HazardSpec.Circle(
                            atomicPos[c], 6f, hazStart, atomicEnd[c],
                            HazardCertainty.DeterministicStatic, atomicIds[c], AidAtomicRay ^ (uint)(c + 1),
                            dangerWeight: 2.5f, actionId: AidAtomicRay));
                    }
                }
                else if (atomicValidCount == 1)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = atomicPos[0],
                        TargetEntityId = atomicIds[0],
                        RadiusYalms = 4.8f,
                        Weight = 5f,
                        StartSec = now,
                        EndSec = atomicEnd[0],
                        TargetPartyMask = PartyBitMask.All8,
                        IsMandatory = true
                    });
                }
                else
                {
                    var stackSlots = default(SlotCandidateBuffer8);
                    var slotAllowed = PartyBitMask.All8;
                    var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                        ? world.Player.PartyPosition.ToMask()
                        : PartyPositionMask.None;
                    var myCarrierIdx = -1;
                    var hasGrouping = false;
                    var earliestEnd = float.PositiveInfinity;

                    for (var c = 0; c < atomicValidCount; c++)
                    {
                        if (atomicEnd[c] < earliestEnd)
                            earliestEnd = atomicEnd[c];
                        if ((uint)atomicSlots[c] < 8u && atomicSlots[c] != selfSlot)
                            slotAllowed = slotAllowed.Without(atomicSlots[c]);

                        var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                            PartyGroupingMode.PartnerPairs,
                            atomicPartyPos[..atomicValidCount],
                            c,
                            out var groupMask,
                            PartnerPairPreset.SupportMelee);
                        if (resolved)
                        {
                            hasGrouping = true;
                            if (selfPosBit != PartyPositionMask.None && (groupMask & selfPosBit) != PartyPositionMask.None)
                                myCarrierIdx = c;
                        }

                        stackSlots[c] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)c,
                            AnchorXZ = atomicPos[c],
                            CoreRadiusYalms = 4.8f,
                            AllowedPositions = resolved ? groupMask : PartyPositionMask.All,
                            IsVitalSlot = true,
                            MinSoakers = 1,
                            MaxSoakers = 1
                        };
                    }

                    if (hasGrouping && myCarrierIdx >= 0)
                    {
                        for (var c = 0; c < atomicValidCount; c++)
                        {
                            if (c == myCarrierIdx)
                                continue;
                            var hazStart = MathF.Max(now, atomicEnd[c] - 0.35f);
                            sink.SubmitHazard(HazardSpec.Circle(
                                atomicPos[c], 6f, hazStart, atomicEnd[c],
                                HazardCertainty.DeterministicStatic, atomicIds[c], AidAtomicRay ^ (uint)(c + 1),
                                dangerWeight: 2.5f, actionId: AidAtomicRay));
                        }
                    }

                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidAtomicRay,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.RoleBalancedPairStack,
                        SlotCount = (byte)atomicValidCount,
                        Slots = stackSlots,
                        ResolveAtSec = earliestEnd,
                        AllowedPartyMask = slotAllowed
                    });
                }
            }

            // Doom Puddle & Jump Pads (P3).
            if (world.HasPrimaryBoss)
            {
                var onBack = world.Player.PositionYalms.Y > world.PrimaryBoss.PositionYalms.Y + 4f;
                if (onBack)
                {
                    if (_activePadCount > 0)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = BackSpotXZ,
                            RadiusYalms = 4f,
                            Weight = 4f,
                            StartSec = now,
                            EndSec = now + 3f,
                            IsMandatory = true,
                            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                        });
                    }
                    return;
                }

                if (!_wormwailActive)
                {
                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        ref readonly var a = ref world.Actors[i];
                        if (a.DataId == OidDoomPuddle && a.EventState != 7)
                        {
                            sink.SubmitHazard(HazardSpec.Circle(world.PrimaryBoss.PosXZ, 14f, now, now + 2f, id: HazardSpec.InstanceId(OidDoomPuddle, a.EntityId), actionId: AidWormwail));
                            break;
                        }
                    }
                }

                if (world.HasStatus(world.Player.EntityId, SidDoom))
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.HealCheck,
                        TargetEntityId = world.Player.EntityId,
                        ActionOrStatusId = SidDoom,
                        TriggerAtSec = now,
                        Severity = 5,
                        HintCode = "un5_doom_exit_puddle"
                    });
                }

                // Guide player to closest active jump pad.
                if (_activePadCount > 0)
                {
                    var foundPad = false;
                    var bestPos = Vector2.Zero;
                    var bestDistSq = float.MaxValue;
                    for (var i = 0; i < _activePadCount; i++)
                    {
                        if (!world.TryFindActor(_activePads[i], out var pad))
                            continue;
                        var d = Vector2.DistanceSquared(pad.PosXZ, world.Player.PosXZ);
                        if (d < bestDistSq)
                        {
                            bestDistSq = d;
                            bestPos = pad.PosXZ;
                            foundPad = true;
                        }
                    }
                    if (foundPad)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = bestPos,
                            RadiusYalms = 2f,
                            Weight = 5f,
                            StartSec = now,
                            EndSec = now + 3f,
                            IsMandatory = true,
                            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                        });
                    }
                }
            }
        }
    }
}
