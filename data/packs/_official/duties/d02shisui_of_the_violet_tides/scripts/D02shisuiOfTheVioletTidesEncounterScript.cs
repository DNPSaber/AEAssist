using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D02shisuiOfTheVioletTides;

/// <summary>
/// Generated from BossModReborn CFC 235 for duty 'd02shisui_of_the_violet_tides' (Territory 1367).
/// </summary>
public sealed class D02shisuiOfTheVioletTidesEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d02shisui_of_the_violet_tides";
    public const uint MapTerritoryId = 1367u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D02shisuiOfTheVioletTidesEncounterScript()
    {
        RegisterBoss(new D021AmikiriModule(), [0x1B0Cu]);
        RegisterBoss(new D022RubyPrincessModule(), [0x1B0Eu]);
        RegisterBoss(new D023ShisuiYohiModule(), [0x1B0Fu]);
    }

    private sealed class D021AmikiriModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(0f, 69.221f);

        public D021AmikiriModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 18f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D02ShisuiOfTheVioletTides/D021Amikiri.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1B2Au], priority: 30, reasonCode: "amikiri_leg"));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1B0Du], priority: 20, reasonCode: "kamikiri"));
            ActivatePersistentComponent(new DigestiveFluidBaitComponent(this, ArenaCenter));
            ActivatePersistentComponent(new BindBaitComponent(this));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2004237u, dropActionId: 8057u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: 2007255u, dropActionId: 0u));
        }

        /// <summary>Guides Digestive Fluid (icon 14) targets to drop 5y voidzone outside 17.5y from center.</summary>
        private sealed class DigestiveFluidBaitComponent(EncounterModule module, Vector2 center) : EncounterComponent(module)
        {
            private const uint IconId = 14u;
            private const uint DigestActionId = 8057u;
            private const uint KamikiriDataId = 0x1B0Du;
            private ulong _targetId;
            private float _endSec;

            public override void Reset() => _targetId = 0UL;
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconId);
                sink.RegisterOwnedActionId(DigestActionId);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == IconId && targetEntityId != 0UL)
                {
                    _targetId = targetEntityId;
                    _endSec = nowSec + 7.2f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == DigestActionId && cast.TargetEntityId == _targetId)
                    _targetId = 0UL;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_targetId == 0UL)
                    return;
                if (world.NowSec > _endSec + 0.5f)
                {
                    _targetId = 0UL;
                    return;
                }
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    if (world.Actors[i].DataId == KamikiriDataId && !world.Actors[i].IsDead)
                        return;
                }
                _targetId = 0UL;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_targetId == 0UL)
                    return;
                if (_targetId == world.Player.EntityId)
                    sink.SubmitHazard(HazardSpec.Circle(center, 17.5f, world.NowSec, _endSec, id: DigestActionId, dangerWeight: 2f, actionId: DigestActionId));
                else if (world.TryFindActor(_targetId, out var target))
                    sink.SubmitHazard(HazardSpec.Circle(target.PosXZ, 5f, world.NowSec, _endSec, id: DigestActionId + 1u, actionId: DigestActionId));
            }
        }

        /// <summary>Tracks Bind bait circle (icon 1, r=3y) until MucalGlob2 or bind voidzone spawns.</summary>
        private sealed class BindBaitComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint IconId = 1u;
            private const uint CastId = 8052u;
            private const uint VoidzoneDataId = 0x1EA0D7u;
            private ulong _targetId;
            private float _endSec;

            public override void Reset() => _targetId = 0UL;
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconId);
                sink.RegisterOwnedActionId(CastId);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == IconId && targetEntityId != 0UL)
                {
                    _targetId = targetEntityId;
                    _endSec = nowSec + 5.8f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == CastId)
                    _targetId = 0UL;
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == VoidzoneDataId)
                    _targetId = 0UL;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_targetId != 0UL && world.NowSec > _endSec + 0.5f)
                    _targetId = 0UL;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_targetId == 0UL || _targetId == world.Player.EntityId)
                    return;
                if (world.TryFindActor(_targetId, out var target))
                    sink.SubmitHazard(HazardSpec.Circle(target.PosXZ, 3f, world.NowSec, _endSec, id: CastId, actionId: CastId));
            }
        }
    }

    private sealed class D022RubyPrincessModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(-0.046f, -208.362f);

        public D022RubyPrincessModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D02ShisuiOfTheVioletTides/D022RubyPrincess.cs
            var seduceKick = new SeduceCoriolisKickComponent(this, ArenaCenter);
            var chasers = new ChasingAoeComponent(this, 9431u, 8061u, 4f, intervalSec: 0.85f, numHits: 7, iconId: 197u);
            var geoEdge = new GeothermalEdgeBaitComponent(this, ArenaCenter);
            ActivatePersistentComponent(seduceKick);
            ActivatePersistentComponent(new SeduceOldChestComponent(this));
            ActivatePersistentComponent(chasers);
            ActivatePersistentComponent(geoEdge);
            ActivatePersistentComponent(new TornadogenesisCleaveComponent(this, seduceKick, geoEdge));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8060u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6f));
        }

        /// <summary>Tracks 13y circle from Seduce (8058) and Coriolis Kick (8059).</summary>
        private sealed class SeduceCoriolisKickComponent(EncounterModule module, Vector2 center) : EncounterComponent(module)
        {
            private const uint SeduceActionId = 8058u;
            private const uint KickActionId = 8059u;
            private bool _active;
            private Vector2 _originXZ;
            private float _endSec;

            public bool IsActive => _active;
            public override void Reset() => _active = false;
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(SeduceActionId);
                sink.RegisterOwnedActionId(KickActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == SeduceActionId)
                {
                    _active = true;
                    _originXZ = center;
                    _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + 8f;
                }
                else if (cast.ActionId == KickActionId)
                {
                    _active = true;
                    _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == KickActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var endSec = _endSec;
                if (_active && endSec > world.NowSec)
                    sink.SubmitHazard(HazardSpec.Circle(_originXZ, 13f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: KickActionId, actionId: KickActionId));
            }
        }

        /// <summary>Tracks Old chests (BattleNpcNameId 6274): enter closed chest during Seduce, avoid otherwise.</summary>
        private sealed class SeduceOldChestComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint HelperDataId = 0x18D6u;
            private const uint ChestNameId = 6274u;
            private const uint OldStatusId = 1259u;
            private const uint SeduceActionId = 8058u;
            private const int MaxChests = 8;

            private readonly Vector2[] _positions = new Vector2[MaxChests];
            private readonly bool[] _open = new bool[MaxChests];
            private int _count;
            private bool _seduceActive;

            public override void Reset()
            {
                _count = 0;
                _seduceActive = false;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == SeduceActionId)
                    _seduceActive = true;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == SeduceActionId)
                    _seduceActive = false;
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (state is not (0x00040008u or 0x00100020u))
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_positions[i], actor.PosXZ) <= 25f)
                    {
                        _open[i] = state == 0x00040008u;
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_count > 0)
                    return;
                for (var i = 0; i < world.Actors.Length && _count < MaxChests; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId == HelperDataId && a.BattleNpcNameId == ChestNameId)
                    {
                        _positions[_count] = a.PosXZ;
                        _open[_count] = false;
                        _count++;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var isOld = world.HasStatus(world.Player.EntityId, OldStatusId);
                for (var i = 0; i < _count; i++)
                {
                    if (_seduceActive && !isOld && !_open[i])
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.SoakDisk,
                            TargetXZ = _positions[i],
                            RadiusYalms = 2.5f,
                            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                            Weight = 7f,
                            StartSec = world.NowSec,
                            EndSec = world.NowSec + 5f,
                            IsMandatory = true
                        });
                    }
                    else if (_open[i] || !_seduceActive || isOld)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(_positions[i], 2.5f, world.NowSec, world.NowSec + 1f, id: 8062u + (uint)i, dangerWeight: 5f));
                    }
                }
            }
        }

        /// <summary>Guides Geothermal Flatulence icon 197 target to run outside 18y from center.</summary>
        private sealed class GeothermalEdgeBaitComponent(EncounterModule module, Vector2 center) : EncounterComponent(module)
        {
            private const uint IconId = 197u;
            private ulong _targetId;
            private float _endSec;

            public bool IsActive => _targetId != 0UL;
            public override void Reset() => _targetId = 0UL;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedHeadmarkerId(IconId);

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == IconId && targetEntityId != 0UL)
                {
                    _targetId = targetEntityId;
                    _endSec = nowSec + 8f;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_targetId != 0UL && world.NowSec > _endSec)
                    _targetId = 0UL;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_targetId != 0UL && _targetId == world.Player.EntityId)
                    sink.SubmitHazard(HazardSpec.Circle(center, 18f, world.NowSec, _endSec, id: 9431u, dangerWeight: 1.5f, actionId: 9431u));
            }
        }

        /// <summary>Suppresses Tornadogenesis cleave while Seduce/Coriolis Kick or Geothermal Flatulence is active.</summary>
        private sealed class TornadogenesisCleaveComponent(EncounterModule module, SeduceCoriolisKickComponent seduceKick, GeothermalEdgeBaitComponent geoEdge) : EncounterComponent(module)
        {
            private readonly CleaveComponent _inner = new(module, 8063u, HazardShape.Cone, 9.6f, 1.047f, enemyOids: [0x1B0Eu]);
            public override void Reset() => _inner.Reset();
            public override void RegisterOwnedIds(IMechanicSink sink) => _inner.RegisterOwnedIds(sink);
            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastStarted(in caster, in cast, nowSec);
            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastFinished(in caster, in cast, nowSec);
            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastCancelled(in caster, in cast, nowSec);
            public override void OnActorDeath(in EncounterActor actor, float nowSec) => _inner.OnActorDeath(in actor, nowSec);
            public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => _inner.OnActorDestroyed(in actor, nowSec);
            public override void Update(in EncounterWorldView world) => _inner.Update(in world);
            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!seduceKick.IsActive && !geoEdge.IsActive)
                    _inner.Emit(in world, sink);
            }
        }
    }

    private sealed class D023ShisuiYohiModule : EncounterModule
    {
        public D023ShisuiYohiModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, -433.2f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D02ShisuiOfTheVioletTides/D023ShisuiYohi.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1B10u, 0x1C87u], priority: 30, reasonCode: "shisui_add"));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1B11u], priority: 15, reasonCode: "churn"));
            ActivatePersistentComponent(new BlackTideComponent(this));
            ActivatePersistentComponent(new Gaze(this, 8066u, invertLookAt: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 2.5f, actionId: 8070u, iconId: 0u, tetherId: 0u, isTankBuster: false, defaultDurationSec: 15f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 2.5f, actionId: 8069u, iconId: 0u, tetherId: 0u, isTankBuster: false, defaultDurationSec: 30f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 8064u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Predicts Black Tide (13y circle) after 10+ WaterSplashVisual casts.</summary>
        private sealed class BlackTideComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint VisualActionId = 8067u;
            private const uint BlackTideActionId = 8065u;
            private int _splashCount;
            private Vector2 _posXZ;
            private float _endSec;

            public override void Reset() => _splashCount = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(VisualActionId);
                sink.RegisterOwnedActionId(BlackTideActionId);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == VisualActionId)
                {
                    _splashCount++;
                    _posXZ = caster.PosXZ;
                    _endSec = nowSec + 4f;
                }
                else if (cast.ActionId == BlackTideActionId)
                {
                    _splashCount = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_splashCount >= 10 && world.NowSec > _endSec + 2f)
                    _splashCount = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var endSec = _endSec;
                if (_splashCount >= 10 && endSec > world.NowSec)
                    sink.SubmitHazard(HazardSpec.Circle(_posXZ, 13f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: BlackTideActionId, actionId: BlackTideActionId));
            }
        }
    }
}
