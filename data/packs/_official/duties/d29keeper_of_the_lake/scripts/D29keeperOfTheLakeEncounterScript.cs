using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D29keeperOfTheLake;

/// <summary>
/// Generated from BossModReborn CFC 32 for duty 'd29keeper_of_the_lake' (Territory 1063).
/// </summary>
public sealed class D29keeperOfTheLakeEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d29keeper_of_the_lake";
    public const uint MapTerritoryId = 1063u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D29keeperOfTheLakeEncounterScript()
    {
        RegisterBoss(new D291EinhanderModule(), [0x3927u]);
        RegisterBoss(new D292MagitekGunshipModule(), [0xE68u]);
        RegisterBoss(new D293MidgardsormrModule(), [0x392Au]);
    }

    private sealed class D291EinhanderModule : EncounterModule
    {
        public D291EinhanderModule()
            : base(ArenaBoundsSpec.CustomMultiDiff(
                new Vector2(18.75f, -16.95f),
                19.5f,
                0f,
                [
                    ArenaCutout.Rect(new Vector2(36.824f, -25.291f), 20f, 1.25f, -67.333f * MathF.PI / 180f),
                    ArenaCutout.Rect(new Vector2(1f, -8.1f), 20f, 1.4f, -65f * MathF.PI / 180f)
                ]))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D29KeeperOfTheLake/D291Einhander.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29275u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29272u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29271u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 29620u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 29273u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class D292MagitekGunshipModule : EncounterModule
    {
        public D292MagitekGunshipModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(8.565f, -149.745f), 18.85f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D29KeeperOfTheLake/D292MagitekGunship.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xE6Fu, 0xE70u, 0xE71u, 0xE72u, 0xE69u], priority: 20, reasonCode: "cohort_add"));
            ActivatePersistentComponent(new FlamethrowerComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1435u, HazardShape.Cone, 10.8f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1433u, HazardShape.Rect, 32.8f, 2.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2005194u, dropActionId: 3411u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3392u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
        }

        /// <summary>Keeps Flamethrower cone (18y, 120 deg) active across all 6 hits.</summary>
        private sealed class FlamethrowerComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint FirstActionId = 3389u;
            private const uint RestActionId = 3390u;
            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _endSec;
            private int _hits;

            public override void Reset()
            {
                _active = false;
                _hits = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(FirstActionId);
                sink.RegisterOwnedActionId(RestActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != FirstActionId)
                    return;
                _active = true;
                _hits = 0;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facingRad = cast.RotationRad;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.5f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (FirstActionId or RestActionId))
                    return;
                if (++_hits >= 6)
                {
                    _active = false;
                    _hits = 0;
                }
                else
                {
                    _endSec = nowSec + 1.5f;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 2.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var endSec = _endSec;
                if (_active && endSec > world.NowSec)
                    sink.SubmitHazard(HazardSpec.Cone(_originXZ, _facingRad, 18f, 1.047f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: FirstActionId, actionId: FirstActionId));
            }
        }
    }

    private sealed class D293MidgardsormrModule : EncounterModule
    {
        public D293MidgardsormrModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-40.8f, -78.2f), 18.8f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D29KeeperOfTheLake/D293Midgardsormr.cs
            ActivatePersistentComponent(new StackWithCastComponent(this, 29283u, 6f, repeatActionId: 29284u, repeatCount: 4, defaultDurationSec: 5f));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [29286u, 29287u, 29288u], [0f, 6f, 12f], [6f, 12f, 20f], intervalSec: 2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29889u, HazardShape.Rect, 40f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29280u, HazardShape.Rect, 40f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29888u, HazardShape.Circle, 22f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29278u, HazardShape.Circle, 22f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new MirageAdmonishmentComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29279u, HazardShape.DonutSector, 39f, 20.5f, 1.571f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new DisgustDelayedRaidwideComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 29602u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 29281u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Tracks Disgust raidwide from visual cast 29891 until delayed hit 29892 (+0.5s).</summary>
        private sealed class DisgustDelayedRaidwideComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint VisualActionId = 29891u;
            private const uint HitActionId = 29892u;
            private const float DelaySec = 0.5f;
            private bool _active;
            private ulong _sourceEntityId;
            private float _triggerAtSec;

            public override void Reset()
            {
                _active = false;
                _sourceEntityId = 0UL;
                _triggerAtSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(VisualActionId);
                sink.RegisterOwnedActionId(HitActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != VisualActionId)
                    return;
                _active = true;
                _sourceEntityId = caster.EntityId;
                _triggerAtSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f) + DelaySec;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == HitActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _triggerAtSec + 1f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    SourceEntityId = _sourceEntityId,
                    ActionOrStatusId = HitActionId,
                    TriggerAtSec = _triggerAtSec,
                    Severity = 3,
                    HintCode = "raidwide"
                });
            }
        }

        /// <summary>Tracks Mirage Dragon Admonishment rects (40x12) triggered by timeline 0x11D3.</summary>
        private sealed class MirageAdmonishmentComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint ActionId = 29290u;
            private struct PendingRect
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly PendingRect[] _rects = new PendingRect[4];
            private int _count;

            public override void Reset() => _count = 0;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(ActionId);

            public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
            {
                if (timelineId != 0x11D3u || actor.DataId is not (0x392Cu or 0x392Bu) || _count >= _rects.Length)
                    return;
                _rects[_count++] = new PendingRect { OriginXZ = actor.PosXZ, FacingRad = actor.FacingRad, EndSec = nowSec + 12f };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == ActionId)
                    _count = 0;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _rects[i].EndSec + 0.5f)
                        _rects[i] = _rects[--_count];
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var r = ref _rects[i];
                    sink.SubmitHazard(HazardSpec.Rect(r.OriginXZ, r.FacingRad, 40f, 6f, MathF.Max(world.NowSec, r.EndSec - 0.35f), r.EndSec, id: ActionId + (uint)i, actionId: ActionId));
                }
            }
        }
    }
}
