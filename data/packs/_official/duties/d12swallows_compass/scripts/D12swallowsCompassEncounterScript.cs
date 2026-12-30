using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D12swallowsCompass;

/// <summary>
/// Generated from BossModReborn CFC 536 for duty 'd12swallows_compass' (Territory 768).
/// </summary>
public sealed class D12swallowsCompassEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d12swallows_compass";
    public const uint MapTerritoryId = 768u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D12swallowsCompassEncounterScript()
    {
        RegisterBoss(new D121OtenguModule(), [0x21D6u]);
        RegisterBoss(new D122DaidarabotchiModule(), [0x21D8u]);
        RegisterBoss(new D123QitianDashengModule(), [0x21D9u, 0x21DAu]);
        RegisterBoss(new D120RiverHikagiriModule(), [0x222Au]);
    }

    private sealed class D121OtenguModule : EncounterModule
    {
        public D121OtenguModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-240f, 0f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D12SwallowsCompass/D121Otengu.cs
            ActivatePersistentComponent(new TenguBiComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 11160u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new Gaze(this, 11159u, invertLookAt: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 11158u, HazardShape.Rect, 62.7f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 11157u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 11156u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        /// <summary>TenguBi (0x21D7) 1.5y voidzones suppressed once FlamesOfHate (11160) begins or completes.</summary>
        private sealed class TenguBiComponent : EncounterComponent
        {
            private const uint OidTenguBi = 0x21D7u;
            private const uint AidFlamesOfHate = 11160u;
            private const int MaxDetonated = 16;

            private readonly ulong[] _detonated = new ulong[MaxDetonated];
            private int _detonatedCount;

            public TenguBiComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_detonated, 0, _detonatedCount);
                _detonatedCount = 0;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidFlamesOfHate)
                    MarkDetonated(caster.EntityId);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidFlamesOfHate)
                    MarkDetonated(caster.EntityId);
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidTenguBi)
                    return;
                for (var i = _detonatedCount - 1; i >= 0; i--)
                {
                    if (_detonated[i] == actor.EntityId)
                    {
                        var rem = _detonatedCount - i - 1;
                        if (rem > 0)
                            Array.Copy(_detonated, i + 1, _detonated, i, rem);
                        _detonated[--_detonatedCount] = 0UL;
                        return;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var startSec = world.NowSec;
                var endSec = startSec + 1.0f;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != OidTenguBi || a.IsDead || a.IsCasting || IsDetonated(a.EntityId))
                        continue;

                    sink.SubmitHazard(HazardSpec.Circle(
                        a.PosXZ, 1.5f, startSec, endSec,
                        HazardCertainty.DeterministicStatic, a.EntityId,
                        OidTenguBi ^ unchecked((uint)a.EntityId), dangerWeight: 2f));
                }
            }

            private void MarkDetonated(ulong entityId)
            {
                if (entityId == 0UL || IsDetonated(entityId) || _detonatedCount >= MaxDetonated)
                    return;
                _detonated[_detonatedCount++] = entityId;
            }

            private bool IsDetonated(ulong entityId)
            {
                for (var i = 0; i < _detonatedCount; i++)
                {
                    if (_detonated[i] == entityId)
                        return true;
                }
                return false;
            }
        }
    }

    private sealed class D122DaidarabotchiModule : EncounterModule
    {
        public D122DaidarabotchiModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(25.82f, 314.5f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D12SwallowsCompass/D122Daidarabotchi.cs
            ActivatePersistentComponent(new MudPitComponent(this));
            ActivatePersistentComponent(new MythmakerComponent(this));
            ActivatePersistentComponent(new MirageChasingAoeComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 11165u, HazardShape.Rect, 40.5f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 11166u, HazardShape.Rect, 40.5f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.5f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 11173u, 8f, suppressHeadmarkerId: 135u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 11168u, HazardShape.Cone, 40.5f, 0.262f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
        }

        /// <summary>Growing mud pit voidzone (large 14y, medium 11y, small 8y); largest active tier wins.</summary>
        private sealed class MudPitComponent : EncounterComponent
        {
            private const uint OidSmall = 0x1EA98Au;
            private const uint OidMedium = 0x1EA98Bu;
            private const uint OidLarge = 0x1EA98Cu;

            public MudPitComponent(EncounterModule module) : base(module) { }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var bestTier = 0;
                var bestPos = Vector2.Zero;
                var bestId = 0UL;
                var bestRadius = 0f;

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.IsDead || a.EventState == 7)
                        continue;

                    if (a.DataId == OidLarge && bestTier < 3)
                    {
                        bestTier = 3;
                        bestPos = a.PosXZ;
                        bestId = a.EntityId;
                        bestRadius = 14f;
                        break;
                    }
                    if (a.DataId == OidMedium && bestTier < 2)
                    {
                        bestTier = 2;
                        bestPos = a.PosXZ;
                        bestId = a.EntityId;
                        bestRadius = 11f;
                    }
                    else if (a.DataId == OidSmall && bestTier < 1)
                    {
                        bestTier = 1;
                        bestPos = a.PosXZ;
                        bestId = a.EntityId;
                        bestRadius = 8f;
                    }
                }

                if (bestTier > 0)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        bestPos, bestRadius, world.NowSec, world.NowSec + 1.0f,
                        HazardCertainty.DeterministicStatic, bestId, OidSmall + (uint)bestTier, dangerWeight: 2f));
                }
            }
        }

        /// <summary>Raidwide hint delayed 5.1s after MythmakerVisual (11171) until Mythmaker (11172) hits.</summary>
        private sealed class MythmakerComponent : EncounterComponent
        {
            private const uint AidVisual = 11171u;
            private const uint AidResolve = 11172u;

            private bool _active;
            private ulong _sourceId;
            private float _endSec;

            public MythmakerComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _sourceId = 0UL;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVisual);
                sink.RegisterOwnedActionId(AidResolve);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidVisual)
                {
                    _active = true;
                    _sourceId = caster.EntityId;
                    _endSec = nowSec + 5.1f;
                }
                else if (cast.ActionId == AidResolve)
                {
                    _active = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    SourceEntityId = _sourceId,
                    ActionOrStatusId = AidResolve,
                    TriggerAtSec = _endSec,
                    Severity = 3,
                    HintCode = "raidwide"
                });
            }
        }

        /// <summary>Mirage (11169/11170, Icon 1) 4y chasing AoEs (5 hits, 1.0s interval) with 4.0s first cast support.</summary>
        private sealed class MirageChasingAoeComponent : EncounterComponent
        {
            private const uint AidFirst = 11169u;
            private const uint AidRest = 11170u;
            private const uint IconMirage = 1u;
            private const float Radius = 4f;
            private const float IntervalSec = 1.0f;
            private const int MaxHits = 5;
            private const int MaxChasers = 8;

            private struct Chaser
            {
                public ulong TargetId;
                public Vector2 LastPosXZ;
                public float NextHitSec;
                public int HitsRemaining;
            }

            private readonly Chaser[] _chasers = new Chaser[MaxChasers];
            private int _count;

            public MirageChasingAoeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_chasers, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFirst);
                sink.RegisterOwnedActionId(AidRest);
                sink.RegisterOwnedHeadmarkerId(IconMirage);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconMirage || targetEntityId == 0UL || _count >= MaxChasers)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_chasers[i].TargetId == targetEntityId)
                    {
                        _chasers[i].NextHitSec = nowSec + 5.0f;
                        _chasers[i].HitsRemaining = MaxHits;
                        return;
                    }
                }

                _chasers[_count++] = new Chaser
                {
                    TargetId = targetEntityId,
                    LastPosXZ = actor.PosXZ,
                    NextHitSec = nowSec + 5.0f,
                    HitsRemaining = MaxHits
                };
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidFirst)
                    return;

                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.0f;

                var matchIdx = -1;
                var bestDistSq = float.MaxValue;
                for (var i = 0; i < _count; i++)
                {
                    var dSq = Vector2.DistanceSquared(_chasers[i].LastPosXZ, pos);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        matchIdx = i;
                    }
                }

                if (matchIdx >= 0)
                {
                    _chasers[matchIdx].LastPosXZ = pos;
                    _chasers[matchIdx].NextHitSec = endSec;
                }
                else if (_count < MaxChasers)
                {
                    _chasers[_count++] = new Chaser
                    {
                        TargetId = 0UL,
                        LastPosXZ = pos,
                        NextHitSec = endSec,
                        HitsRemaining = MaxHits
                    };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidFirst && cast.ActionId != AidRest)
                    return;

                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var matchIdx = -1;
                var bestDistSq = float.MaxValue;
                for (var i = 0; i < _count; i++)
                {
                    var dSq = Vector2.DistanceSquared(_chasers[i].LastPosXZ, pos);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        matchIdx = i;
                    }
                }

                if (matchIdx < 0)
                    return;

                _chasers[matchIdx].LastPosXZ = pos;
                _chasers[matchIdx].HitsRemaining--;
                if (_chasers[matchIdx].HitsRemaining <= 0)
                    RemoveAt(matchIdx);
                else
                    _chasers[matchIdx].NextHitSec = nowSec + IntervalSec;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _chasers[i].NextHitSec + 2.5f)
                    {
                        RemoveAt(i);
                        continue;
                    }
                    if (_chasers[i].TargetId != 0UL && world.TryFindActor(_chasers[i].TargetId, out var target) && !target.IsDead)
                        _chasers[i].LastPosXZ = target.PosXZ;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _chasers[i];
                    var id = AidFirst ^ (uint)(i + 1) ^ unchecked((uint)c.TargetId);
                    sink.SubmitHazard(HazardSpec.Circle(
                        c.LastPosXZ, Radius, world.NowSec, c.NextHitSec,
                        HazardCertainty.AllyOwnedDynamic, c.TargetId, id, dangerWeight: 2f, isTrailingWave: true, actionId: AidFirst));
                }
            }

            private void RemoveAt(int idx)
            {
                var rem = _count - idx - 1;
                if (rem > 0)
                    Array.Copy(_chasers, idx + 1, _chasers, idx, rem);
                _chasers[--_count] = default;
            }
        }
    }

    private sealed class D123QitianDashengModule : EncounterModule
    {
        private bool _seenBossAlive;

        public D123QitianDashengModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(15f, -245f), 19.5f))
        {
            RegisterComponents();
        }

        public override void ResetRun()
        {
            _seenBossAlive = false;
            base.ResetRun();
        }

        public override bool IsEncounterComplete(in EncounterWorldView world)
        {
            var anyAlive = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if ((actor.DataId == 0x21D9u || actor.DataId == 0x21DAu) && !actor.IsDead)
                {
                    anyAlive = true;
                    break;
                }
            }

            if (anyAlive)
            {
                _seenBossAlive = true;
                return false;
            }

            return _seenBossAlive;
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D12SwallowsCompass/D123QitianDasheng.cs
            ActivatePersistentComponent(new BothEndsOutKnockbackComponent(this));
            ActivatePersistentComponent(new TheLongEndKnockbackComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 11188u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 11184u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 11179u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 11177u, HazardShape.Donut, 40f, 6f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 11183u, HazardShape.Donut, 40f, 6f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 11176u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 11182u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 62.4f, 3f, actionId: 0u, iconId: 0u, tetherId: 41u, isTankBuster: false, defaultDurationSec: 5.1f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 11185u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 11178u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 11528u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 11174u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 11527u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        /// <summary>Shape-gated 30y radial knockback for BothEndsOut (11176/11182) only when standing inside the 8y circle.</summary>
        private sealed class BothEndsOutKnockbackComponent : EncounterComponent
        {
            private const uint AidBothEndsOut = 11176u;
            private const uint AidBothEndsOutShadow = 11182u;
            private const float RadiusSq = 64f;
            private const int MaxCasts = 4;

            private struct CastEntry
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float EndSec;
            }

            private readonly CastEntry[] _casts = new CastEntry[MaxCasts];
            private int _count;

            public BothEndsOutKnockbackComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_casts, 0, _count);
                _count = 0;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidBothEndsOut or AidBothEndsOutShadow) || _count >= MaxCasts)
                    return;

                _casts[_count++] = new CastEntry
                {
                    CasterId = caster.EntityId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + (cast.ActionId == AidBothEndsOutShadow ? 7f : 6f)
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidBothEndsOut or AidBothEndsOutShadow))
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
                    if (world.NowSec > _casts[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var playerPos = world.Player.PosXZ;
                var mask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _casts[i];
                    if (Vector2.DistanceSquared(playerPos, c.OriginXZ) > RadiusSq)
                        continue;

                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = c.OriginXZ,
                        DistanceYalms = 30f,
                        StartSec = MathF.Max(world.NowSec, c.EndSec - 0.35f),
                        EndSec = c.EndSec,
                        IsRadial = true,
                        ImmuneCanNegate = true,
                        TargetPartyMask = mask
                    });
                }
            }

            private void RemoveAt(int idx)
            {
                var rem = _count - idx - 1;
                if (rem > 0)
                    Array.Copy(_casts, idx + 1, _casts, idx, rem);
                _casts[--_count] = default;
            }
        }

        /// <summary>Tethered 20y knockback for TheLongEnd (11175/11181, Tether 41) from Boss (0x21D9) or Shadow (0x21DA).</summary>
        private sealed class TheLongEndKnockbackComponent : EncounterComponent
        {
            private const uint OidBoss = 0x21D9u;
            private const uint OidShadow = 0x21DAu;
            private const uint AidTheLongEnd = 11175u;
            private const uint AidTheLongEndShadow = 11181u;
            private const uint TetherTheLongEnd = 41u;
            private const int MaxTethers = 4;

            private struct TetherEntry
            {
                public ulong SourceId;
                public ulong TargetId;
                public float RangeYalms;
                public float ActivationSec;
            }

            private readonly TetherEntry[] _tethers = new TetherEntry[MaxTethers];
            private int _count;

            public TheLongEndKnockbackComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_tethers, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTheLongEnd);
                sink.RegisterOwnedActionId(AidTheLongEndShadow);
                sink.RegisterOwnedTetherId(TetherTheLongEnd);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherTheLongEnd || source.DataId is not (OidBoss or OidShadow))
                    return;

                var range = source.DataId == OidShadow ? 42.4f : 62.4f;
                for (var i = 0; i < _count; i++)
                {
                    if (_tethers[i].SourceId == source.EntityId)
                    {
                        _tethers[i].TargetId = tether.TargetEntityId;
                        _tethers[i].RangeYalms = range;
                        _tethers[i].ActivationSec = nowSec + 5.1f;
                        return;
                    }
                }

                if (_count < MaxTethers)
                {
                    _tethers[_count++] = new TetherEntry
                    {
                        SourceId = source.EntityId,
                        TargetId = tether.TargetEntityId,
                        RangeYalms = range,
                        ActivationSec = nowSec + 5.1f
                    };
                }
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != 0u && tether.TetherId != TetherTheLongEnd)
                    return;
                var graceEnd = nowSec + 0.5f;
                for (var i = 0; i < _count; i++)
                {
                    if (_tethers[i].SourceId == source.EntityId
                        || (tether.TargetEntityId != 0UL && _tethers[i].TargetId == tether.TargetEntityId)
                        || _tethers[i].TargetId == source.EntityId)
                        _tethers[i].ActivationSec = MathF.Min(_tethers[i].ActivationSec, graceEnd);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidTheLongEnd or AidTheLongEndShadow)
                    RemoveBySource(caster.EntityId);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _tethers[i].ActivationSec + 1.0f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var mask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var t = ref _tethers[i];
                    if (!world.TryFindActor(t.SourceId, out var src) || !world.TryFindActor(t.TargetId, out var target))
                        continue;

                    var isTarget = world.Player.EntityId == t.TargetId;
                    if (!isTarget)
                    {
                        var dir = target.PosXZ - src.PosXZ;
                        var lenSq = dir.LengthSquared();
                        if (lenSq <= 0.01f)
                            continue;
                        var len = MathF.Sqrt(lenSq);
                        var fwd = dir / len;
                        var rel = world.Player.PosXZ - src.PosXZ;
                        var along = Vector2.Dot(rel, fwd);
                        var perp = MathF.Abs((rel.X * fwd.Y) - (rel.Y * fwd.X));
                        if (along < 0f || along > t.RangeYalms || perp > 3f)
                            continue;
                    }

                    var startSec = MathF.Max(world.NowSec, t.ActivationSec - 0.35f);
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = src.PosXZ,
                        DistanceYalms = 20f,
                        StartSec = startSec,
                        EndSec = t.ActivationSec,
                        IsRadial = true,
                        ImmuneCanNegate = true,
                        TargetPartyMask = mask
                    });
                }
            }

            private void RemoveBySource(ulong sourceId)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_tethers[i].SourceId == sourceId)
                        RemoveAt(i);
                }
            }

            private void RemoveAt(int idx)
            {
                var rem = _count - idx - 1;
                if (rem > 0)
                    Array.Copy(_tethers, idx + 1, _tethers, idx, rem);
                _tethers[--_count] = default;
            }
        }
    }

    private sealed class D120RiverHikagiriModule : EncounterModule
    {
        private static readonly uint[] TrashOids = [0x222Au, 0x2228u, 0x2229u, 0x222Bu, 0x222Cu, 0x2221u];

        public D120RiverHikagiriModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(219.82f, 53.38f), 6.22f, 24.12f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D12SwallowsCompass/D120RiverHikagiri.cs
            ActivatePersistentComponent(new HallwayBoundsComponent(this));
            ActivatePersistentComponent(new UpwellComponent(this));
            ActivatePersistentComponent(new AddsPriorityComponent(this, TrashOids, priority: 0, reasonCode: "hallway_trash"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 11381u, HazardShape.Donut, 60f, 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 11380u, HazardShape.Circle, 6.45f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 11378u, HazardShape.Cone, 16.55f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 11270u, StatusId = 0u, Severity = 3, HintCode = "upwell_wave_knockback" },
            ]));
        }

        private static bool IsInHallway(Vector2 pos, bool firstHallway) =>
            firstHallway
                ? pos.X is >= 210f and <= 230f && pos.Y is >= 25f and <= 130f
                : pos.X is >= 278f and <= 298f && pos.Y is >= -156f and <= -48f;

        private static bool IsNorthHalf(Vector2 pos, bool firstHallway) =>
            firstHallway ? pos.Y < 77.5f : pos.Y < -103.2f;

        private static ArenaBoundsSpec GetHalfBounds(bool firstHallway, bool northHalf) =>
            firstHallway
                ? (northHalf
                    ? ArenaBoundsSpec.Rect(new Vector2(219.82f, 53.38f), 6.22f, 24.12f)
                    : ArenaBoundsSpec.Rect(new Vector2(220.38f, 102.25f), 6.28f, 24.75f))
                : (northHalf
                    ? ArenaBoundsSpec.Rect(new Vector2(287.86f, -128.15f), 6.17f, 24.95f)
                    : ArenaBoundsSpec.Rect(new Vector2(288.30f, -76.64f), 6.55f, 26.56f));

        /// <summary>Updates bounding rect as the player moves between hallway halves.</summary>
        private sealed class HallwayBoundsComponent : EncounterComponent
        {
            private bool _firstHallway = true;
            private bool _northHalf = true;
            private bool _initialized;

            public HallwayBoundsComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _initialized = false;
                _firstHallway = true;
                _northHalf = true;
                Module.ClearArenaModifier(10);
            }

            public override void Update(in EncounterWorldView world)
            {
                var first = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ.Y > 0f : world.Player.PosXZ.Y > 0f;
                var north = IsNorthHalf(world.Player.PosXZ, first);
                if (!_initialized || first != _firstHallway || north != _northHalf)
                {
                    _initialized = true;
                    _firstHallway = first;
                    _northHalf = north;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, GetHalfBounds(first, north));
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_initialized)
                    sink.SetArenaBounds(GetHalfBounds(_firstHallway, _northHalf));
            }
        }

        /// <summary>Upwell (11270) hallway wave with LoS wall shadows and 30y directional knockback.</summary>
        private sealed class UpwellComponent : EncounterComponent
        {
            private const uint AidUpwell = 11270u;
            private const int MaxWaves = 4;

            private struct WaveEntry
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly WaveEntry[] _waves = new WaveEntry[MaxWaves];
            private int _count;

            public UpwellComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_waves, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidUpwell);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidUpwell || _count >= MaxWaves)
                    return;

                var first = caster.PosXZ.Y > 0f;
                if (!IsInHallway(caster.PosXZ, first))
                    return;

                _waves[_count++] = new WaveEntry
                {
                    CasterId = caster.EntityId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidUpwell)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_waves[i].CasterId == caster.EntityId)
                        RemoveAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _waves[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var first = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ.Y > 0f : world.Player.PosXZ.Y > 0f;
                var playerNorth = IsNorthHalf(world.Player.PosXZ, first);
                var mask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var w = ref _waves[i];
                    if ((w.OriginXZ.Y > 0f) != first)
                        continue;
                    if (IsNorthHalf(w.OriginXZ, first) != playerNorth)
                        continue;

                    var blockers = BuildWallBlockers(w.OriginXZ, out var blockerCount);
                    var startSec = MathF.Max(world.NowSec, w.EndSec - 0.5f);
                    var spec = new LineOfSightShelterSpec
                    {
                        Id = AidUpwell ^ unchecked((uint)w.CasterId),
                        Mode = LineOfSightMode.Radial,
                        OriginXZ = w.OriginXZ,
                        MaxRangeYalms = 50f,
                        FacingRad = w.FacingRad,
                        HalfWidthYalms = 10f,
                        StartSec = startSec,
                        EndSec = w.EndSec,
                        SafeInsideHitbox = false,
                        BlockersImpassable = true,
                        DangerWeight = 4f,
                        OwnerEntityId = w.CasterId,
                        TargetPartyMask = PartyBitMask.All8,
                        Blockers = blockers,
                        BlockerCount = blockerCount
                    };
                    sink.SubmitLineOfSightShelter(in spec);

                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = w.OriginXZ,
                        DirectionRad = w.FacingRad,
                        DistanceYalms = 30f,
                        StartSec = startSec,
                        EndSec = w.EndSec,
                        IsRadial = false,
                        ImmuneCanNegate = true,
                        TargetPartyMask = mask
                    });
                }
            }

            private static LineOfSightBlockerBuffer16 BuildWallBlockers(Vector2 origin, out byte count)
            {
                var buf = default(LineOfSightBlockerBuffer16);
                if (origin.Y > 0f)
                {
                    if (origin.Y < 50f)
                    {
                        buf[0] = new LineOfSightBlocker(new Vector2(221.0f, 45.0f), 1.6f);
                        buf[1] = new LineOfSightBlocker(new Vector2(217.8f, 51.0f), 1.6f);
                        buf[2] = new LineOfSightBlocker(new Vector2(221.4f, 65.0f), 1.6f);
                        count = 3;
                    }
                    else
                    {
                        buf[0] = new LineOfSightBlocker(new Vector2(217.9f, 97.5f), 1.5f);
                        buf[1] = new LineOfSightBlocker(new Vector2(222.2f, 103.8f), 1.5f);
                        buf[2] = new LineOfSightBlocker(new Vector2(220.2f, 120.5f), 1.6f);
                        count = 3;
                    }
                }
                else
                {
                    if (origin.Y <= -130f)
                    {
                        buf[0] = new LineOfSightBlocker(new Vector2(289.5f, -128.4f), 1.6f);
                        buf[1] = new LineOfSightBlocker(new Vector2(286.0f, -122.5f), 1.6f);
                        count = 2;
                    }
                    else
                    {
                        buf[0] = new LineOfSightBlocker(new Vector2(289.5f, -76.4f), 1.6f);
                        buf[1] = new LineOfSightBlocker(new Vector2(286.0f, -69.5f), 1.6f);
                        buf[2] = new LineOfSightBlocker(new Vector2(289.9f, -55.4f), 1.6f);
                        count = 3;
                    }
                }
                return buf;
            }

            private void RemoveAt(int idx)
            {
                var rem = _count - idx - 1;
                if (rem > 0)
                    Array.Copy(_waves, idx + 1, _waves, idx, rem);
                _waves[--_count] = default;
            }
        }
    }
}
