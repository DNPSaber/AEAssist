using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D08akadaemiaAnyder;

/// <summary>
/// Generated from BossModReborn CFC 661 for duty 'd08akadaemia_anyder' (Territory 841).
/// </summary>
public sealed class D08akadaemiaAnyderEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d08akadaemia_anyder";
    public const uint MapTerritoryId = 841u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D08akadaemiaAnyderEncounterScript()
    {
        RegisterBoss(new D081CladoselacheModule(), [0x27ABu, 0x27ACu]);
        RegisterBoss(new D082MorbolMarquisModule(), [0x249Eu]);
        RegisterBoss(new D083QuetzalcoatlModule(), [0x28DAu]);
    }

    private sealed class D081CladoselacheModule : EncounterModule
    {
        private bool _seenBossAlive;

        public D081CladoselacheModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-305f, 211.5f), 19.47f))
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
                if ((actor.DataId == 0x27ABu || actor.DataId == 0x27ACu) && !actor.IsDead)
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
            // Source: Shadowbringers/Dungeon/D08AkadaemiaAnyder/D081Cladoselache.cs
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2003103u, dropActionId: 0u));
            // Verified against CN Lumina and FFLogs v2 (diff=10, Ky1V8M3YBZHhzJ9v#1):
            // HM 135 (0x0087) @ 216.1s == 15877u (4.0s); 15880/15881 ta=false -> SourceActor; 15882/15883 ta=true (8.0s).
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 15877u, 8f, suppressHeadmarkerId: 135u, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15880u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15882u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15883u, HazardShape.Cone, 50f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15881u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 15876u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 15878u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class D082MorbolMarquisModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(-224f, -38f);
        private static readonly ArenaCutout[] DoorwayCutouts =
        [
            ArenaCutout.Rect(new Vector2(-224f, -13f), 25f, 1.1f),
            ArenaCutout.Rect(new Vector2(-224f, -63f), 25f, 1.1f),
        ];

        private static ArenaBoundsSpec BuildArena() =>
            ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 24.45f, 0f, DoorwayCutouts);

        public D082MorbolMarquisModule()
            : base(BuildArena())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D08AkadaemiaAnyder/D082MorbolMarquis.cs
            ActivatePersistentComponent(new ExtensibleTendrilsPutridBreathComponent(this));
            ActivatePersistentComponent(new LeashTankBusterComponent(this, triggerActionId: 15890u));
            ActivatePersistentComponent(new LeashTankBusterComponent(this, triggerActionId: 15892u));
            ActivatePersistentComponent(new BlossomArenaChangesComponent(this));
            // FFLogs HM 120 (0x0078, 6x) @ 401.0s == 15893u (5.0s).
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 15893u, 8f, suppressHeadmarkerId: 120u, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 15895u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>5-hit rotating cross (15888/15889) followed by 90-degree PutridBreath cone (15890).</summary>
        private sealed class ExtensibleTendrilsPutridBreathComponent : EncounterComponent
        {
            private const uint AidFirst = 15888u;
            private const uint AidRest = 15889u;
            private const uint AidBreath = 15890u;

            private bool _showFirst;
            private bool _breathActive;
            private ulong _casterId;
            private Vector2 _firstOriginXZ;
            private float _firstFacingRad;
            private float _activationSec;
            private int _remainingCasts;

            public ExtensibleTendrilsPutridBreathComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _showFirst = false;
                _breathActive = false;
                _casterId = 0UL;
                _activationSec = 0f;
                _remainingCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFirst);
                sink.RegisterOwnedActionId(AidRest);
                sink.RegisterOwnedActionId(AidBreath);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidFirst)
                    return;

                _showFirst = true;
                _breathActive = true;
                _casterId = caster.EntityId;
                _remainingCasts = 5;
                _activationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                _firstOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _firstFacingRad = cast.RotationRad;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidFirst or AidRest)
                {
                    _showFirst = false;
                    if (_remainingCasts > 0)
                        _remainingCasts--;
                }
                else if (cast.ActionId == AidBreath)
                {
                    _breathActive = false;
                    _remainingCasts = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_breathActive && world.NowSec > _activationSec + 35.0f)
                {
                    _breathActive = false;
                    _showFirst = false;
                    _remainingCasts = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_showFirst)
                {
                    var activationSec = _activationSec;
                    if (activationSec <= world.NowSec)
                        return;
                    sink.SubmitHazard(HazardSpec.Cross(
                        _firstOriginXZ, _firstFacingRad, 25f, 3f,
                        MathF.Max(world.NowSec, activationSec - 0.35f), activationSec,
                        HazardCertainty.DeterministicStatic, _casterId, AidFirst, dangerWeight: 2f, actionId: AidFirst));
                    return;
                }

                if (!_breathActive || !world.HasPrimaryBoss)
                    return;

                var boss = world.PrimaryBoss;
                if (_remainingCasts > 0)
                {
                    var delay1 = _activationSec + ((5 - _remainingCasts) * 6.1f);
                    if (delay1 - world.NowSec <= 2.5f)
                    {
                        sink.SubmitHazard(HazardSpec.Cross(
                            boss.PosXZ, boss.FacingRad + (MathF.PI * 0.25f), 25f, 3f,
                            MathF.Max(world.NowSec, delay1 - 0.35f), delay1,
                            HazardCertainty.DeterministicStatic, boss.EntityId, AidRest, dangerWeight: 2f, actionId: AidRest));
                    }
                }

                var delay2 = _activationSec + 27.1f;
                if (delay2 - world.NowSec <= 4.9f)
                {
                    sink.SubmitHazard(HazardSpec.Cone(
                        boss.PosXZ, boss.FacingRad, 25f, MathF.PI * 0.25f,
                        MathF.Max(world.NowSec, delay2 - 0.35f), delay2,
                        HazardCertainty.DeterministicStatic, boss.EntityId, AidBreath, dangerWeight: 2f, actionId: AidBreath));
                }
            }
        }

        /// <summary>Delayed Lash (15894) double-hit tankbuster alert following PutridBreath (15890) or SapShowerVisual (15892).</summary>
        private sealed class LeashTankBusterComponent : EncounterComponent
        {
            private const uint AidLash = 15894u;
            private readonly uint _triggerActionId;

            private bool _active;
            private ulong _sourceId;
            private ulong _targetId;
            private float _triggerAtSec;

            public LeashTankBusterComponent(EncounterModule module, uint triggerActionId) : base(module)
            {
                _triggerActionId = triggerActionId;
            }

            public override void Reset()
            {
                _active = false;
                _sourceId = 0UL;
                _targetId = 0UL;
                _triggerAtSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidLash);
                if (_triggerActionId != 15890u)
                    sink.RegisterOwnedActionId(_triggerActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_active && cast.ActionId != _triggerActionId)
                    _active = false;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == _triggerActionId)
                {
                    _active = true;
                    _sourceId = caster.EntityId;
                    _targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.TargetId;
                    _triggerAtSec = nowSec + 3.4f;
                }
                else if (cast.ActionId == AidLash)
                {
                    _active = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _triggerAtSec + 2.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = _sourceId,
                    TargetEntityId = _targetId,
                    ActionOrStatusId = AidLash,
                    TriggerAtSec = _triggerAtSec,
                    Severity = 4,
                    HintCode = "lash_tankbuster"
                });
            }
        }

        /// <summary>Blue (0x00010002) and Yellow (0x00100020) blossom quadrant hazards (exact Cone + DonutSector).</summary>
        private sealed class BlossomArenaChangesComponent : EncounterComponent
        {
            private const uint OidBlossom = 0x1EA1A1u;
            private const float HalfAngleRad = MathF.PI * 0.25f;

            private byte _mode;

            public BlossomArenaChangesComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _mode = 0;

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId != OidBlossom)
                    return;

                var state = ((uint)param1 << 16) | param2;
                _mode = state switch
                {
                    0x00100020u => 1, // Yellow: -45 deg and +135 deg
                    0x00010002u => 2, // Blue: +45 deg and -135 deg
                    _ => 0
                };
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_mode == 0)
                    return;

                var a1 = _mode == 1 ? -MathF.PI * 0.25f : MathF.PI * 0.25f;
                var a2 = _mode == 1 ? MathF.PI * 0.75f : -MathF.PI * 0.75f;
                var startSec = world.NowSec;
                var endSec = startSec + 1.0f;

                sink.SubmitHazard(HazardSpec.Cone(
                    ArenaCenterXZ, a1, 10f, HalfAngleRad, startSec, endSec,
                    HazardCertainty.DeterministicStatic, 0UL, OidBlossom + 1u, dangerWeight: 5f));
                sink.SubmitHazard(HazardSpec.Cone(
                    ArenaCenterXZ, a2, 10f, HalfAngleRad, startSec, endSec,
                    HazardCertainty.DeterministicStatic, 0UL, OidBlossom + 2u, dangerWeight: 5f));

                sink.SubmitHazard(new HazardSpec
                {
                    Id = OidBlossom + 3u,
                    Shape = HazardShape.DonutSector,
                    Certainty = HazardCertainty.DeterministicStatic,
                    OriginXZ = ArenaCenterXZ,
                    FacingRad = a1,
                    Param1 = 25f,
                    Param2 = 15f,
                    Param3 = HalfAngleRad,
                    TargetPartyMask = PartyBitMask.All8,
                    StartSec = startSec,
                    EndSec = endSec,
                    DangerWeight = 5f
                });
                sink.SubmitHazard(new HazardSpec
                {
                    Id = OidBlossom + 4u,
                    Shape = HazardShape.DonutSector,
                    Certainty = HazardCertainty.DeterministicStatic,
                    OriginXZ = ArenaCenterXZ,
                    FacingRad = a2,
                    Param1 = 25f,
                    Param2 = 15f,
                    Param3 = HalfAngleRad,
                    TargetPartyMask = PartyBitMask.All8,
                    StartSec = startSec,
                    EndSec = endSec,
                    DangerWeight = 5f
                });
            }
        }
    }

    private sealed class D083QuetzalcoatlModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(0f, -379f);
        private static readonly ArenaCutout[] SouthCutout =
        [
            ArenaCutout.Rect(new Vector2(0f, -359f), 20f, 1.1f),
        ];

        private static ArenaBoundsSpec BuildArena() =>
            ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 19.46f, 0f, SouthCutout);

        public D083QuetzalcoatlModule()
            : base(BuildArena())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D08AkadaemiaAnyder/D083Quetzalcoatl.cs
            ActivatePersistentComponent(new ExpandingOrbComponent(this));
            ActivatePersistentComponent(new OrbCollectingComponent(this));
            // Verified against CN Lumina and FFLogs v2:
            // HM 188 (0x00BC, 20x) @ 740.2s == 15899u (4.7s); 15900 ta=true (4.7s); 15903 (15.0s) & 15906 (5.0s) ta=false -> SourceActor.
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 15899u, 5f, suppressHeadmarkerId: 188u, defaultDurationSec: 4.7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15900u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15903u, HazardShape.Donut, 40f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 15.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15906u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 15907u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 15908u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Growing circle hazards from ExpandingOrb (0x1EAB51), scaling radius by 1y per 4 pulses.</summary>
        private sealed class ExpandingOrbComponent : EncounterComponent
        {
            private const uint OidExpandingOrb = 0x1EAB51u;
            private const uint AidExpandingOrb = 15904u;
            private const uint AidWindingCurrent = 15903u;
            private const int MaxOrbs = 8;

            private struct OrbEntry
            {
                public ulong EntityId;
                public Vector2 PosXZ;
            }

            private readonly OrbEntry[] _orbs = new OrbEntry[MaxOrbs];
            private int _count;
            private int _numCasts;

            public ExpandingOrbComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_orbs, 0, _count);
                _count = 0;
                _numCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidExpandingOrb);

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId != OidExpandingOrb)
                    return;

                var state = ((uint)param1 << 16) | param2;
                if (state == 0x00100020u)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (_orbs[i].EntityId == actor.EntityId)
                            return;
                    }
                    if (_count < MaxOrbs)
                        _orbs[_count++] = new OrbEntry { EntityId = actor.EntityId, PosXZ = actor.PosXZ };
                }
                else if (state == 0x00010002u)
                {
                    for (var i = _count - 1; i >= 0; i--)
                    {
                        if (_orbs[i].EntityId == actor.EntityId)
                        {
                            var rem = _count - i - 1;
                            if (rem > 0)
                                Array.Copy(_orbs, i + 1, _orbs, i, rem);
                            _orbs[--_count] = default;
                            return;
                        }
                    }
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidWindingCurrent)
                    _numCasts = 0;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidExpandingOrb)
                    _numCasts++;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var size = Math.Clamp(1.5f + (_numCasts / 4), 0f, 12f);
                var startSec = world.NowSec;
                var endSec = startSec + 1.1f;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var o = ref _orbs[i];
                    sink.SubmitHazard(HazardSpec.Circle(
                        o.PosXZ, size, startSec, endSec,
                        HazardCertainty.DeterministicStatic, o.EntityId,
                        AidExpandingOrb ^ unchecked((uint)o.EntityId), dangerWeight: 2f, actionId: AidExpandingOrb));
                }
            }
        }

        /// <summary>Guides player to soak the nearest active CollectableOrb (0x28DB).</summary>
        private sealed class OrbCollectingComponent : EncounterComponent
        {
            private const uint OidCollectableOrb = 0x28DBu;
            private const uint AidCollected = 15901u;
            private const uint AidUncollected = 17170u;
            private const uint AidShockingPlumage = 15906u;
            private const int MaxOrbs = 16;

            private struct OrbEntry
            {
                public ulong EntityId;
                public Vector2 PosXZ;
            }

            private readonly OrbEntry[] _orbs = new OrbEntry[MaxOrbs];
            private int _count;
            private float _plumageEndSec;

            public OrbCollectingComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_orbs, 0, _count);
                _count = 0;
                _plumageEndSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCollected);
                sink.RegisterOwnedActionId(AidUncollected);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidCollectableOrb || _count >= MaxOrbs)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_orbs[i].EntityId == actor.EntityId)
                        return;
                }
                _orbs[_count++] = new OrbEntry { EntityId = actor.EntityId, PosXZ = actor.PosXZ };
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidCollectableOrb)
                    RemoveById(actor.EntityId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidShockingPlumage)
                    _plumageEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 1.1f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidShockingPlumage)
                    _plumageEndSec = 0f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidCollected or AidUncollected)
                    RemoveById(caster.EntityId);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var playerPos = world.Player.PosXZ;
                var bestIdx = 0;
                var bestDistSq = Vector2.DistanceSquared(playerPos, _orbs[0].PosXZ);
                for (var i = 1; i < _count; i++)
                {
                    var dSq = Vector2.DistanceSquared(playerPos, _orbs[i].PosXZ);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }

                var mask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                var endSec = _plumageEndSec > world.NowSec ? _plumageEndSec : world.NowSec + 2.0f;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _orbs[bestIdx].PosXZ,
                    RadiusYalms = 0.7f,
                    TargetEntityId = _orbs[bestIdx].EntityId,
                    TargetPartyMask = mask,
                    Weight = 5f,
                    StartSec = world.NowSec,
                    EndSec = endSec,
                    IsMandatory = true
                });
            }

            private void RemoveById(ulong entityId)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_orbs[i].EntityId == entityId)
                    {
                        var rem = _count - i - 1;
                        if (rem > 0)
                            Array.Copy(_orbs, i + 1, _orbs, i, rem);
                        _orbs[--_count] = default;
                        return;
                    }
                }
            }
        }
    }
}
