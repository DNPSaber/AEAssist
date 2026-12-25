using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.TK5fa995;

/// <summary>
/// Generated from BossModReborn CFC 790 for duty 't_k5fa_995' (Territory 995).
/// </summary>
public sealed class TK5fa995EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t_k5fa_995";
    public const uint MapTerritoryId = 995u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public TK5fa995EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Endwalker/Trial/T02Hydaelyn/T02Hydaelyn.cs
        ActivatePersistentComponent(new ExodusComponent(this));
        ActivatePersistentComponent(new WeaponTrackerComponent(this));
        ActivatePersistentComponent(new LightwaveComponent(this));
        ActivatePersistentComponent(new EchoesComponent(this));
        ActivatePersistentComponent(new ParhelicCircleComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26060u, HazardShape.Rect, 45f, 15f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 40f, 0.785f, actionId: 26069u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 27738u, 5f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 27737u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26063u, HazardShape.Rect, 45f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26062u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 4f, actionId: 26070u, iconId: 0u));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 26064u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 26072u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 26071u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
        ]));
    }

    private sealed class ExodusComponent(EncounterModule module) : EncounterComponent(module)
    {
        private int _crystalsDestroyed;
        private float _activationSec;

        public override void Reset()
        {
            _crystalsDestroyed = 0;
            _activationSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(26066u);

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == 0x34ECu && ++_crystalsDestroyed == 6)
                _activationSec = nowSec + 7.2f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 26066u)
                _activationSec = 0f;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_activationSec > 0f && world.NowSec <= _activationSec + 0.5f)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = 26066u,
                    TriggerAtSec = _activationSec,
                    Severity = 4,
                    HintCode = "exodus_raidwide"
                });
            }
        }
    }

    private sealed class WeaponTrackerComponent(EncounterModule module) : EncounterComponent(module)
    {
        private enum ShapeKind : byte { None, Circle, Donut, Cross }
        private ShapeKind _shape;
        private Vector2 _originXZ;
        private float _facingRad;
        private float _endSec;

        public override void Reset() => _shape = ShapeKind.None;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(26255u);
            sink.RegisterOwnedActionId(26055u);
            sink.RegisterOwnedActionId(26056u);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != 2273u)
                return;
            if (status.ExtraParam == 0x1B4)
                _shape = ShapeKind.Circle;
            else if (status.ExtraParam == 0x1B5)
                _shape = ShapeKind.Donut;
            else
                return;

            _originXZ = Module.CurrentBounds.CenterXZ;
            _facingRad = 0f;
            _endSec = nowSec + 6f;
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != 2273u)
                return;
            _shape = ShapeKind.Cross;
            _originXZ = actor.PosXZ;
            _facingRad = actor.FacingRad;
            _endSec = nowSec + 6.9f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 26255u or 26055u or 26056u)
                _shape = ShapeKind.None;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_shape == ShapeKind.None)
                return;
            var start = MathF.Max(world.NowSec, _endSec - 0.35f);
            var spec = _shape switch
            {
                ShapeKind.Circle => HazardSpec.Circle(_originXZ, 10f, start, _endSec, id: 26055u),
                ShapeKind.Donut => HazardSpec.Donut(_originXZ, 5f, 40f, start, _endSec, id: 26056u),
                _ => HazardSpec.Cross(_originXZ, _facingRad, 40f, 5f, start, _endSec, id: 26255u)
            };
            sink.SubmitHazard(in spec);
        }
    }

    private sealed class LightwaveComponent(EncounterModule module) : EncounterComponent(module)
    {
        private readonly ulong[] _waves = new ulong[8];
        private int _count;

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(26058u);

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 26058u)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_waves[i] == caster.EntityId)
                    return;
            }
            if (_count < _waves.Length)
                _waves[_count++] = caster.EntityId;
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_waves[i] == actor.EntityId)
                {
                    var rem = _count - i - 1;
                    if (rem > 0) Array.Copy(_waves, i + 1, _waves, i, rem);
                    _count--;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                if (!world.TryFindActor(_waves[i], out var w) || w.IsDead)
                    continue;
                var spec = HazardSpec.Rect(w.PosXZ, w.FacingRad, 16f, 8f, world.NowSec, world.NowSec + 1.1f, backLengthYalms: 12f, ownerEntityId: w.EntityId, id: 26058u + (uint)i);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class EchoesComponent(EncounterModule module) : EncounterComponent(module)
    {
        private ulong _targetId;
        private int _numCasts;
        private float _endSec;

        public override void Reset()
        {
            _targetId = 0UL;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(305u);
            sink.RegisterOwnedActionId(26065u);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != 305u)
                return;
            _targetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            _numCasts = 0;
            _endSec = nowSec + 5f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 26065u && _targetId != 0UL)
            {
                if (++_numCasts >= 5)
                {
                    _targetId = 0UL;
                    _numCasts = 0;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_targetId == 0UL || !world.TryFindActor(_targetId, out var t))
                return;
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly,
                TargetXZ = t.PosXZ,
                RadiusYalms = 5.5f,
                TargetEntityId = t.EntityId,
                TargetPartyMask = PartyBitMask.All8,
                Weight = 5f,
                StartSec = world.NowSec,
                EndSec = MathF.Max(world.NowSec + 0.5f, _endSec),
                IsMandatory = true
            });
        }
    }

    private sealed class ParhelicCircleComponent(EncounterModule module) : EncounterComponent(module)
    {
        private readonly Vector2[] _centers = new Vector2[16];
        private int _count;
        private float _endSec;

        public override void Reset() => _count = 0;
        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(26061u);

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId is not (0x1EB24Cu or 0x1EB24Du))
                return;

            var c = Module.CurrentBounds.CenterXZ;
            var dir = MechanicsMath.DirectionFromFacing(actor.FacingRad);
            _endSec = nowSec + 7.6f;

            if (actor.DataId == 0x1EB24Cu)
            {
                if (_count < _centers.Length)
                    _centers[_count++] = c;
                var start = dir * 17f;
                for (var i = 1; i < 7 && _count < _centers.Length; i++)
                {
                    var rad = i * (MathF.PI / 3f);
                    var s = MathF.Sin(rad);
                    var co = MathF.Cos(rad);
                    _centers[_count++] = c + new Vector2((start.X * co) - (start.Y * s), (start.X * s) + (start.Y * co));
                }
            }
            else
            {
                var start = dir * 8f;
                for (var i = 1; i < 4 && _count < _centers.Length; i++)
                {
                    var rad = (-60f + (i * 120f)) * (MathF.PI / 180f);
                    var s = MathF.Sin(rad);
                    var co = MathF.Cos(rad);
                    _centers[_count++] = c + new Vector2((start.X * co) - (start.Y * s), (start.X * s) + (start.Y * co));
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 26061u)
                _count = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var start = MathF.Max(world.NowSec, _endSec - 0.35f);
            for (var i = 0; i < _count; i++)
            {
                var spec = HazardSpec.Circle(_centers[i], 6f, start, _endSec, id: 26061u + (uint)i);
                sink.SubmitHazard(in spec);
            }
        }
    }
}
