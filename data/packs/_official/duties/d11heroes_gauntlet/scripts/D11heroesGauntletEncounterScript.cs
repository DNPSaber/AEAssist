using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D11heroesGauntlet;

/// <summary>
/// Hand-refined encounter script from BossModReborn CFC 737 for duty 'd11heroes_gauntlet' (Territory 916).
/// </summary>
public sealed class D11heroesGauntletEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d11heroes_gauntlet";
    public const uint MapTerritoryId = 916u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D11heroesGauntletEncounterScript()
    {
        RegisterBoss(new D111SpectralThiefModule(), [0x2DECu]);
        RegisterBoss(new D112SpectralNecromancerModule(), [0x2DF1u]);
        RegisterBoss(new D113SpectralBerserkerModule(), [0x2EFDu]);
    }

    private sealed class D111SpectralThiefModule : EncounterModule
    {
        public D111SpectralThiefModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-680f, 450f), 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D11HeroesGauntlet/D111SpectralThief.cs
            // Verified against CN Lumina and FFLogs v2 (diff=10, VxhDP3RgL2GQFk74#16):
            // 20439 (3.0s, ta=false -> SourceActor); HM 169 (8x) == 21455 (6.0s); HM 198 (3+1=4x) == 20427 + 20318 TB.
            var cowardsCunning = ActivatePersistentComponent(new SimpleAoeComponent(this, 20439u, HazardShape.Rect, 60f, 1f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new VacuumBladePapercutterComponent(this, cowardsCunning));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 21455u, 5f, suppressHeadmarkerId: 169u, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 20427u, StatusId = 0u, HeadmarkerId = 198u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 20428u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Tracks dash marker Vacuum Blade (circle 15) and Papercutter (rect 80x14), suppressed during Coward's Cunning.</summary>
        private sealed class VacuumBladePapercutterComponent(EncounterModule module, SimpleAoeComponent cowardsCunning) : EncounterComponent(module)
        {
            private const uint OidBoss = 0x2DECu;
            private const uint OidMarker = 0x1EAED9u;
            private const uint SidDash = 2193u;
            private const uint AidPapercutter1 = 20434u;
            private const uint AidPapercutter2 = 20433u;
            private const uint AidVacuumBlade1 = 20577u;
            private const uint AidVacuumBlade2 = 20578u;
            private const float DashDelaySec = 8.1f;
            private const int MaxAoes = 8;

            private struct DashAoe
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public bool IsCircle;
                public float EndSec;
                public uint HazardId;
            }

            private readonly DashAoe[] _aoes = new DashAoe[MaxAoes];
            private int _count;
            private bool _pending;
            private ushort _pendingExtra;
            private float _pendingEndSec;

            public override void Reset()
            {
                Array.Clear(_aoes, 0, _count);
                _count = 0;
                _pending = false;
                _pendingExtra = 0;
                _pendingEndSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidPapercutter1);
                sink.RegisterOwnedActionId(AidPapercutter2);
                sink.RegisterOwnedActionId(AidVacuumBlade1);
                sink.RegisterOwnedActionId(AidVacuumBlade2);
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.DataId != OidBoss || status.StatusId != SidDash)
                    return;
                if (status.ExtraParam is not (0xB0 or 0xB1 or 0xB2))
                    return;

                _pending = true;
                _pendingExtra = status.ExtraParam;
                _pendingEndSec = nowSec + DashDelaySec;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidPapercutter1 or AidPapercutter2 or AidVacuumBlade1 or AidVacuumBlade2)
                {
                    Array.Clear(_aoes, 0, _count);
                    _count = 0;
                    _pending = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_pending && _count == 0)
                {
                    var isCircle = _pendingExtra == 0xB0;
                    var facingRad = _pendingExtra == 0xB2 ? 89.999f * (MathF.PI / 180f) : -0.003f * (MathF.PI / 180f);
                    for (var i = 0; i < world.Actors.Length && _count < MaxAoes; i++)
                    {
                        ref readonly var a = ref world.Actors[i];
                        if (a.DataId != OidMarker)
                            continue;

                        _aoes[_count] = new DashAoe
                        {
                            OriginXZ = a.PosXZ,
                            FacingRad = facingRad,
                            IsCircle = isCircle,
                            EndSec = _pendingEndSec,
                            HazardId = 0x111000u + (uint)_count
                        };
                        _count++;
                    }
                    if (_count > 0 || world.NowSec > _pendingEndSec + 1f)
                        _pending = false;
                }

                if (_count > 0 && world.NowSec > _aoes[0].EndSec + 1.5f)
                {
                    Array.Clear(_aoes, 0, _count);
                    _count = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0 || cowardsCunning.ActiveCount > 0)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var aoe = ref _aoes[i];
                    var startSec = MathF.Max(world.NowSec, aoe.EndSec - 0.5f);
                    var spec = aoe.IsCircle
                        ? HazardSpec.Circle(aoe.OriginXZ, 15f, startSec, aoe.EndSec, id: aoe.HazardId, dangerWeight: 2f)
                        : HazardSpec.Rect(aoe.OriginXZ, aoe.FacingRad, 40f, 7f, startSec, aoe.EndSec, backLengthYalms: 40f, id: aoe.HazardId, dangerWeight: 2f);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class D112SpectralNecromancerModule : EncounterModule
    {
        private const float DegToRad = MathF.PI / 180f;

        public D112SpectralNecromancerModule()
            : base(ArenaBoundsSpec.CustomDiff(new Vector2(-450f, -531f), 19.5f, 0f, new Vector2(-470f, -531f), 1.25f, 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D11HeroesGauntlet/D112SpectralNecromancer.cs
            var voidzone = ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2011180u, dropActionId: 0u, despawnEventState: 7));
            ActivatePersistentComponent(new PainMireComponent(this, voidzone));
            ActivatePersistentComponent(new NecrobombsComponent(this));
            ActivatePersistentComponent(new BurstComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 9.25f, 0f, actionId: 20323u, iconId: 23u, tetherId: 0u, isTankBuster: false));
            // 20317 (5.0s, ta=true -> CastLocation); 20321 (5.0s, ta=false -> SourceActor); HM 198 == 20318 TB.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20317u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20321u, HazardShape.Cone, 40f, 60f * DegToRad, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Cleanse, ActionId = 0u, StatusId = 910u, Severity = 4, HintCode = "cleanse" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 20320u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 20318u, StatusId = 0u, HeadmarkerId = 198u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        /// <summary>Pain Mire (20388) ground circle suppressed once a Bleed Voidzone already covers the arena.</summary>
        private sealed class PainMireComponent(EncounterModule module, VoidzoneComponent voidzone) : EncounterComponent(module)
        {
            private const uint AidPainMire = 20388u;
            private const float RadiusYalms = 9f;
            private const int MaxCasts = 8;

            private struct CastEntry
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly CastEntry[] _casts = new CastEntry[MaxCasts];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_casts, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidPainMire);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidPainMire || _count >= MaxCasts)
                    return;

                _casts[_count++] = new CastEntry
                {
                    CasterId = caster.EntityId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.5f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidPainMire)
                    return;

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_casts[i].CasterId == caster.EntityId)
                        RemoveAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _casts[i].EndSec + 0.15f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0 || voidzone.ZoneCount > 0)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _casts[i];
                    var spec = HazardSpec.Circle(c.OriginXZ, RadiusYalms, MathF.Max(world.NowSec, c.EndSec - 0.5f), c.EndSec, ownerEntityId: c.CasterId, id: AidPainMire ^ (uint)i, dangerWeight: 1.5f, actionId: AidPainMire);
                    sink.SubmitHazard(in spec);
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_casts, index + 1, _casts, index, remaining);
                _casts[--_count] = default;
            }
        }

        /// <summary>Tracks chasing crawling necrobombs tethered with TetherID 79 while no baitaway icon 23 is active.</summary>
        private sealed class NecrobombsComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OidNecrobombFirst = 0x2DF2u;
            private const uint OidNecrobombLast = 0x2DF9u;
            private const uint TetherCrawling = 79u;
            private const uint IconBaitaway = 23u;
            private const uint AidDeathThroes = 20323u;
            private const float BombRadiusYalms = 8f;
            private const int MaxBombs = 16;

            private readonly ulong[] _bombIds = new ulong[MaxBombs];
            private int _count;
            private float _baitSuppressUntilSec;

            public override void Reset()
            {
                Array.Clear(_bombIds, 0, _count);
                _count = 0;
                _baitSuppressUntilSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconBaitaway);
                sink.RegisterOwnedTetherId(TetherCrawling);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == IconBaitaway)
                    _baitSuppressUntilSec = nowSec + 5f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidDeathThroes)
                    _baitSuppressUntilSec = 0f;
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherCrawling || source.DataId < OidNecrobombFirst || source.DataId > OidNecrobombLast)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_bombIds[i] == source.EntityId)
                        return;
                }
                if (_count < MaxBombs)
                    _bombIds[_count++] = source.EntityId;
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId == 0u || tether.TetherId == TetherCrawling)
                    RemoveById(source.EntityId);
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveById(actor.EntityId);

            public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveById(actor.EntityId);

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0 || world.NowSec < _baitSuppressUntilSec)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    var id = _bombIds[i];
                    if (!world.TryFindActor(id, out var bomb) || bomb.IsDead)
                        continue;

                    var spec = HazardSpec.Circle(bomb.PosXZ, BombRadiusYalms, world.NowSec, world.NowSec + 1f, ownerEntityId: id, id: 0x112B0000u ^ unchecked((uint)id), dangerWeight: 2f);
                    sink.SubmitHazard(in spec);
                }
            }

            private void RemoveById(ulong entityId)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_bombIds[i] == entityId)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0)
                            Array.Copy(_bombIds, i + 1, _bombIds, i, remaining);
                        _bombIds[--_count] = 0UL;
                    }
                }
            }
        }

        /// <summary>Tracks necrobomb Burst (radius 8 circle) telegraphed by ModelState 54 until any Burst1..8 finishes.</summary>
        private sealed class BurstComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const ushort BurstModelState = 54;
            private const float BurstRadiusYalms = 8f;
            private const float ConservativeDelaySec = 6f;
            private const int MaxBursts = 16;

            private struct BurstEntry
            {
                public ulong EntityId;
                public Vector2 OriginXZ;
                public float EndSec;
            }

            private readonly BurstEntry[] _aoes = new BurstEntry[MaxBursts];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_aoes, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(20322u);
                sink.RegisterOwnedActionId(21429u);
                sink.RegisterOwnedActionId(21430u);
                sink.RegisterOwnedActionId(21431u);
                sink.RegisterOwnedActionId(20324u);
                sink.RegisterOwnedActionId(21432u);
                sink.RegisterOwnedActionId(21433u);
                sink.RegisterOwnedActionId(21434u);
            }

            public override void OnActorModelStateChanged(in EncounterActor actor, ushort oldState, ushort newState, float nowSec)
            {
                if (newState != BurstModelState || oldState == BurstModelState || _count >= MaxBursts)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_aoes[i].EntityId == actor.EntityId)
                        return;
                }

                _aoes[_count++] = new BurstEntry
                {
                    EntityId = actor.EntityId,
                    OriginXZ = actor.PosXZ,
                    EndSec = nowSec + ConservativeDelaySec
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0)
                    return;

                switch (cast.ActionId)
                {
                    case 20322u:
                    case 21429u:
                    case 21430u:
                    case 21431u:
                    case 20324u:
                    case 21432u:
                    case 21433u:
                    case 21434u:
                        Array.Clear(_aoes, 0, _count);
                        _count = 0;
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _aoes[i].EndSec + 6f)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0)
                            Array.Copy(_aoes, i + 1, _aoes, i, remaining);
                        _aoes[--_count] = default;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var aoe = ref _aoes[i];
                    var endSec = MathF.Max(world.NowSec + 0.5f, aoe.EndSec);
                    var spec = HazardSpec.Circle(aoe.OriginXZ, BurstRadiusYalms, MathF.Max(world.NowSec, endSec - 0.5f), endSec, ownerEntityId: aoe.EntityId, id: 0x112C0000u ^ unchecked((uint)aoe.EntityId), dangerWeight: 2f);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class D113SpectralBerserkerModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(750f, 482f);
        private static readonly ArenaBoundsSpec DefaultArenaBounds = ArenaBoundsSpec.Rect(ArenaCenterXZ, 22.5f, 22.5f);

        private static readonly ArenaCutout[] CrossCornerCutouts =
        [
            ArenaCutout.Rect(new Vector2(735f, 467f), 5f, 5f),
            ArenaCutout.Rect(new Vector2(765f, 467f), 5f, 5f),
            ArenaCutout.Rect(new Vector2(735f, 497f), 5f, 5f),
            ArenaCutout.Rect(new Vector2(765f, 497f), 5f, 5f)
        ];

        private static readonly ArenaBoundsSpec CrossArenaBounds = ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 20f, 20f, CrossCornerCutouts);

        public D113SpectralBerserkerModule()
            : base(DefaultArenaBounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D11HeroesGauntlet/D113SpectralBerserker.cs
            ActivatePersistentComponent(new BeastlyFuryArenaChangeComponent(this));
            ActivatePersistentComponent(new WildAnguishRubbleComponent(this));
            ActivatePersistentComponent(new CratersWildRampageComponent(this));
            ActivatePersistentComponent(new WildRageKnockbackComponent(this));
            // Explicit Lumina durations: 21002 (3.7s, r=100 CL), 21003 (2.5s, r=100 CL), 20995 (5.7s, ta=true CL).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21002u, HazardShape.Rect, 50f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21003u, HazardShape.Rect, 50f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20995u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.7f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 20996u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 21004u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Telegraphs Beastly Fury edge/corner loss and shrinks the arena to the Cross(20, 10) platform on MapEffect 0x0B.</summary>
        private sealed class BeastlyFuryArenaChangeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidBeastlyFury = 21004u;

            // Exact difference Square(22.5) \ Cross(20, 10) decomposed into 4 corner squares + 4 edge strips.
            private static readonly (Vector2 Center, float HalfW, float HalfL)[] DropRects =
            [
                (new Vector2(733.75f, 465.75f), 6.25f, 6.25f),
                (new Vector2(766.25f, 465.75f), 6.25f, 6.25f),
                (new Vector2(733.75f, 498.25f), 6.25f, 6.25f),
                (new Vector2(766.25f, 498.25f), 6.25f, 6.25f),
                (new Vector2(728.75f, 482f), 1.25f, 10f),
                (new Vector2(771.25f, 482f), 1.25f, 10f),
                (new Vector2(750f, 460.75f), 10f, 1.25f),
                (new Vector2(750f, 503.25f), 10f, 1.25f)
            ];

            private bool _isCrossArena;
            private bool _telegraphActive;
            private float _endSec;

            public override void Reset()
            {
                _isCrossArena = false;
                _telegraphActive = false;
                _endSec = 0f;
                Module.ClearArenaModifier(10);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidBeastlyFury && !_isCrossArena)
                {
                    _telegraphActive = true;
                    _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f) + 1.1f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x0B && mapEffect.State == 0x00020001u)
                {
                    _isCrossArena = true;
                    _telegraphActive = false;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, CrossArenaBounds);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_telegraphActive)
                    return;

                var startSec = MathF.Max(world.NowSec, _endSec - 0.5f);
                for (var i = 0; i < DropRects.Length; i++)
                {
                    var r = DropRects[i];
                    var spec = HazardSpec.Rect(r.Center, 0f, r.HalfL, r.HalfW, startSec, _endSec, backLengthYalms: r.HalfL, id: 0x113A00u + (uint)i, dangerWeight: 3f, actionId: AidBeastlyFury);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        /// <summary>Combines Falling Rock (icon 229 spread 8.5), Wild Anguish 1 (21000 stack 6), and Rubble towers (0x2EFE).</summary>
        private sealed class WildAnguishRubbleComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OidRubble = 0x2EFEu;
            private const uint AidWildAnguish1 = 21000u;
            private const uint AidWildAnguish2 = 21001u;
            private const uint IconSpread = 229u;
            private const uint IconStack = 93u;
            private const float SpreadRadiusYalms = 8.5f;
            private const float StackRadiusYalms = 6f;
            private const float SpreadDurationSec = 6f;
            private const int MaxEntries = 8;

            private struct SpreadEntry
            {
                public ulong TargetId;
                public float StartSec;
                public float EndSec;
            }

            private struct RubbleTower
            {
                public ulong EntityId;
                public Vector2 PosXZ;
                public float RadiusYalms;
                public float EndSec;
            }

            private readonly SpreadEntry[] _spreads = new SpreadEntry[MaxEntries];
            private int _spreadCount;
            private readonly RubbleTower[] _towers = new RubbleTower[MaxEntries];
            private int _towerCount;
            private bool _stackActive;
            private ulong _stackTargetId;
            private float _stackStartSec;
            private float _stackEndSec;

            public override void Reset()
            {
                Array.Clear(_spreads, 0, _spreadCount);
                _spreadCount = 0;
                Array.Clear(_towers, 0, _towerCount);
                _towerCount = 0;
                _stackActive = false;
                _stackTargetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconSpread);
                sink.RegisterOwnedHeadmarkerId(IconStack);
                sink.RegisterOwnedActionId(AidWildAnguish1);
                sink.RegisterOwnedActionId(AidWildAnguish2);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidRubble || _towerCount >= MaxEntries)
                    return;

                _towers[_towerCount++] = new RubbleTower
                {
                    EntityId = actor.EntityId,
                    PosXZ = actor.PosXZ,
                    RadiusYalms = actor.HitboxRadius > 0.1f ? actor.HitboxRadius : 2.5f,
                    EndSec = nowSec + 6.1f
                };
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconSpread || targetEntityId == 0UL)
                    return;

                for (var i = 0; i < _spreadCount; i++)
                {
                    if (_spreads[i].TargetId == targetEntityId)
                    {
                        _spreads[i].StartSec = nowSec;
                        _spreads[i].EndSec = nowSec + SpreadDurationSec;
                        return;
                    }
                }
                if (_spreadCount < MaxEntries)
                    _spreads[_spreadCount++] = new SpreadEntry { TargetId = targetEntityId, StartSec = nowSec, EndSec = nowSec + SpreadDurationSec };
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidWildAnguish1)
                    return;

                _stackActive = true;
                _stackTargetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                _stackStartSec = nowSec;
                _stackEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidWildAnguish1)
                    _stackActive = false;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidWildAnguish1 or AidWildAnguish2))
                    return;

                if (cast.ActionId == AidWildAnguish2 && _spreadCount > 0)
                {
                    // Remove matching target on WildAnguish2 resolution.
                    RemoveSpreadByTarget(cast.TargetEntityId);
                }
                else if (cast.ActionId == AidWildAnguish1 && cast.TargetEntityId != 0UL)
                {
                    RemoveSpreadByTarget(cast.TargetEntityId);
                    _stackActive = false;
                }

                if (cast.HasLocation)
                {
                    RemoveTowersNear(cast.LocationXZ, 8.5f);
                }
                else
                {
                    // Target position will be checked in Update if needed; clear expired towers safely.
                    _pendingTargetClearId = cast.TargetEntityId;
                }
            }

            private ulong _pendingTargetClearId;

            public override void Update(in EncounterWorldView world)
            {
                if (_pendingTargetClearId != 0UL)
                {
                    if (world.TryFindActor(_pendingTargetClearId, out var t))
                        RemoveTowersNear(t.PosXZ, 8.5f);
                    _pendingTargetClearId = 0UL;
                }

                for (var i = _spreadCount - 1; i >= 0; i--)
                {
                    var expired = world.NowSec > _spreads[i].EndSec + 0.1f;
                    var dead = world.TryFindActor(_spreads[i].TargetId, out var a) && a.IsDead;
                    if (expired || dead)
                        RemoveSpreadAt(i);
                }

                if (_spreadCount == 0)
                {
                    Array.Clear(_towers, 0, _towerCount);
                    _towerCount = 0;
                }
                else
                {
                    for (var i = _towerCount - 1; i >= 0; i--)
                    {
                        if (world.NowSec > _towers[i].EndSec + 1f)
                            RemoveTowerAt(i);
                    }
                }

                if (_stackActive && world.NowSec > _stackEndSec + 0.5f)
                    _stackActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var hasAliveRubble = false;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId == OidRubble && !a.IsDead)
                    {
                        hasAliveRubble = true;
                        break;
                    }
                }

                var selfId = world.Player.EntityId;
                var selfIsSpreadTarget = false;
                var selfSpreadEnd = 0f;

                for (var i = 0; i < _spreadCount; i++)
                {
                    ref readonly var s = ref _spreads[i];
                    if (s.TargetId == selfId)
                    {
                        selfIsSpreadTarget = true;
                        selfSpreadEnd = s.EndSec;
                        continue;
                    }
                    if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
                        continue;

                    var id = IconSpread ^ unchecked((uint)s.TargetId) ^ unchecked((uint)(s.TargetId >> 32));
                    sink.SubmitHazard(HazardSpec.Circle(target.PosXZ, SpreadRadiusYalms, s.StartSec, s.EndSec, HazardCertainty.AllyOwnedDynamic, s.TargetId, id, dangerWeight: 2f));
                }

                if (hasAliveRubble)
                {
                    // During quadruple stack, guide spread targets to stack alone on rubble towers.
                    if (selfIsSpreadTarget && _towerCount > 0)
                    {
                        var slots = default(SlotCandidateBuffer8);
                        byte slotCount = 0;
                        var earliest = float.MaxValue;
                        for (var i = 0; i < _towerCount && slotCount < 8; i++)
                        {
                            ref readonly var tw = ref _towers[i];
                            if (tw.EndSec < earliest)
                                earliest = tw.EndSec;
                            slots[slotCount] = new SlotCandidateSpec
                            {
                                SlotIndex = slotCount,
                                AnchorXZ = tw.PosXZ,
                                CoreRadiusYalms = tw.RadiusYalms,
                                AllowedPositions = PartyPositionMask.All,
                                IsVitalSlot = true
                            };
                            slotCount++;
                        }

                        if (slotCount > 0)
                        {
                            sink.SubmitSlotAssignment(new SlotAssignmentSpec
                            {
                                RuleId = AidWildAnguish2,
                                StageIndex = 0,
                                Mode = SlotAssignmentMode.PriorityQueue,
                                SlotCount = slotCount,
                                Slots = slots,
                                ResolveAtSec = MathF.Max(selfSpreadEnd, earliest),
                                AllowedPartyMask = PartyBitMask.All8
                            });
                        }
                    }
                    return;
                }

                if (_stackActive && _stackTargetId != 0UL && _stackTargetId != selfId && world.TryFindActor(_stackTargetId, out var stackTarget) && !stackTarget.IsDead)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = stackTarget.PosXZ,
                        RadiusYalms = StackRadiusYalms * 0.8f,
                        TargetEntityId = _stackTargetId,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = _stackStartSec,
                        EndSec = _stackEndSec,
                        IsMandatory = true
                    });
                }
            }

            private void RemoveTowersNear(Vector2 posXZ, float radius)
            {
                var rSq = radius * radius;
                for (var i = _towerCount - 1; i >= 0; i--)
                {
                    if (Vector2.DistanceSquared(_towers[i].PosXZ, posXZ) <= rSq)
                        RemoveTowerAt(i);
                }
            }

            private void RemoveSpreadByTarget(ulong targetId)
            {
                if (targetId == 0UL)
                    return;
                for (var i = _spreadCount - 1; i >= 0; i--)
                {
                    if (_spreads[i].TargetId == targetId)
                        RemoveSpreadAt(i);
                }
            }

            private void RemoveSpreadAt(int index)
            {
                var remaining = _spreadCount - index - 1;
                if (remaining > 0)
                    Array.Copy(_spreads, index + 1, _spreads, index, remaining);
                _spreads[--_spreadCount] = default;
            }

            private void RemoveTowerAt(int index)
            {
                var remaining = _towerCount - index - 1;
                if (remaining > 0)
                    Array.Copy(_towers, index + 1, _towers, index, remaining);
                _towers[--_towerCount] = default;
            }
        }

        /// <summary>Radial knockback 15y for Wild Rage (20996), emitting the two crater hazard circles unless KB-immune.</summary>
        private sealed class WildRageKnockbackComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidWildRageKnockback = 20996u;
            private static readonly Vector2[] CraterCenters = [new(738f, 482f), new(762f, 482f)];

            private bool _active;
            private Vector2 _originXZ;
            private float _startSec;
            private float _endSec;

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidWildRageKnockback);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidWildRageKnockback)
                    return;

                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.7f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidWildRageKnockback)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.1f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _originXZ,
                    DistanceYalms = 15f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });

                for (var i = 0; i < CraterCenters.Length; i++)
                {
                    var spec = HazardSpec.Circle(CraterCenters[i], 7.5f, _startSec, _endSec, id: 0x113B00u + (uint)i, dangerWeight: 2.5f, actionId: AidWildRageKnockback) with { KnockbackDependent = true };
                    sink.SubmitHazard(in spec);
                }
            }
        }

        /// <summary>Tracks craters (0x1EA1A1, radius 7) as hazards, inverting them into safe zones during Wild Rampage (20999).</summary>
        private sealed class CratersWildRampageComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OidCrater = 0x1EA1A1u;
            private const uint AidWildRampage = 20999u;
            private const float CraterRadiusYalms = 7f;
            private const int MaxCraters = 4;

            private readonly Vector2[] _craters = new Vector2[MaxCraters];
            private int _count;
            private bool _invert;
            private float _endSec;

            public override void Reset()
            {
                Array.Clear(_craters, 0, _count);
                _count = 0;
                _invert = false;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidWildRampage);

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (state != 0x00010002u || actor.DataId != OidCrater || _count >= MaxCraters)
                    return;

                var pos = actor.PosXZ;
                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_craters[i], pos) < 0.01f)
                        return;
                }
                _craters[_count++] = pos;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidWildRampage)
                    return;

                _invert = true;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.5f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidWildRampage)
                    _invert = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var endSec = _endSec;
                if (!_invert || endSec <= world.NowSec)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        var spec = HazardSpec.Circle(_craters[i], CraterRadiusYalms, world.NowSec, world.NowSec + 1f, id: 0x113C00u + (uint)i, dangerWeight: 5f);
                        sink.SubmitHazard(in spec);
                    }
                    return;
                }

                // During Wild Rampage, move inside the closest crater. When only one crater exists, also emit its inverted donut hazard.
                var playerPos = world.Player.PosXZ;
                var bestIdx = 0;
                var bestDistSq = Vector2.DistanceSquared(playerPos, _craters[0]);
                for (var i = 0; i < _count; i++)
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x113D00u + (uint)i,
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = _craters[i],
                        RadiusYalms = CraterRadiusYalms,
                        Label = "SAFE"
                    });

                    var distSq = Vector2.DistanceSquared(playerPos, _craters[i]);
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        bestIdx = i;
                    }
                }

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _craters[bestIdx],
                    RadiusYalms = CraterRadiusYalms - 0.5f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 8f,
                    StartSec = world.NowSec,
                    EndSec = endSec,
                    IsMandatory = true
                });

                if (_count == 1)
                {
                    var inv = HazardSpec.Donut(_craters[0], CraterRadiusYalms, 60f, MathF.Max(world.NowSec, endSec - 0.5f), endSec, id: AidWildRampage, actionId: AidWildRampage, dangerWeight: 3f);
                    sink.SubmitHazard(in inv);
                }
            }
        }
    }
}
