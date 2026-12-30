using System.Numerics;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Criticalengagement1346;

public sealed partial class Criticalengagement1346EncounterScript
{
    private sealed class FTME1TwoHeadedAevisModule : EncounterModule
    {
        public FTME1TwoHeadedAevisModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-900f, 700f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/ForkedTowerMagic/Extreme/FTME1TwoHeadedAevis/FTME1TwoHeadedAevis.cs
            ActivatePersistentComponent(new BreathyDuetComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47641u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50728u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47630u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47639u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47640u, HazardShape.Donut, 60f, 18f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47629u, HazardShape.Donut, 60f, 18f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50727u, HazardShape.Donut, 60f, 18f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47702u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47703u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47685u, HazardShape.Cross, 35f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47686u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50706u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50707u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50708u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47721u, HazardShape.Rect, 60f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47722u, HazardShape.Rect, 60f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50699u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50700u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50701u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50702u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 344u, 6f, durationSec: 5f, clearActionId: 47751u));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47739u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 47749u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" }
            ]));
        }
    }

    private sealed class BreathyDuetComponent(EncounterModule module) : EncounterComponent(module)
    {
        private struct Cluster
        {
            public ulong TargetId;
            public Vector2 Position;
            public float EndSec;
            public bool Casting;
            public bool Resolved;
        }

        private readonly Cluster[] _marks = new Cluster[8];
        private readonly Cluster[] _casts = new Cluster[8];
        private readonly ulong[] _targets = new ulong[2];
        private readonly ulong[] _spent = new ulong[16];
        private readonly int[] _steps = new int[2];
        private int _spentCount;
        private float _first;

        public override void Reset()
        {
            Array.Clear(_marks);
            Array.Clear(_casts);
            Array.Clear(_targets);
            Array.Clear(_steps);
            _spentCount = 0;
            _first = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(47646u);
            sink.RegisterOwnedActionId(47714u);
            sink.RegisterOwnedActionId(47715u);
            sink.RegisterOwnedTetherId(411u);
            for (var id = 722u; id <= 725u; ++id)
                sink.RegisterOwnedHeadmarkerId(id);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (actor.DataId != 0x4A35u || iconId is < 722u or > 725u)
                return;
            var target = targetEntityId != 0 ? targetEntityId : actor.EntityId;
            var index = (int)(iconId - 722u) * 2;
            if (_marks[index].TargetId != 0 && _marks[index].TargetId != target)
                ++index;
            _marks[index].TargetId = target;
            _marks[index].Position = actor.PosXZ;
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == 411u && source.DataId is 0x4C1Bu or 0x4C1Cu)
                _targets[source.DataId == 0x4C1Bu ? 0 : 1] = tether.TargetEntityId;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 47646u)
                _first = cast.EndSec > nowSec ? cast.EndSec : nowSec + 17f;
            if (cast.ActionId is < 50699u or > 50702u)
                return;
            var lane = (int)((cast.ActionId - 50699u) % 2);
            if (_steps[lane] >= 4)
                return;
            ref var live = ref _casts[2 * _steps[lane] + lane];
            live.Position = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            live.Casting = true;
            live.EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + (cast.ActionId <= 50700u ? 17.3f : 1.3f);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 47714u or 47715u && _spentCount < _spent.Length)
                _spent[_spentCount++] = caster.EntityId;
            if (cast.ActionId is < 50699u or > 50702u)
                return;
            var lane = (int)((cast.ActionId - 50699u) % 2);
            if (_steps[lane] >= 4)
                return;
            ref var live = ref _casts[2 * _steps[lane] + lane];
            live.Resolved = true;
            live.EndSec = nowSec;
            ++_steps[lane];
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_first > 0f && world.NowSec > _first + 14f)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_first <= 0f)
                return;
            for (var lane = 0; lane < 2; ++lane)
            {
                for (var step = Math.Max(0, _steps[lane] - 1); step < Math.Min(4, _steps[lane] + 2); ++step)
                {
                    ref readonly var live = ref _casts[2 * step + lane];
                    var idx = 2 * step;
                    if (_marks[idx].TargetId != _targets[lane])
                        ++idx;
                    ref readonly var mark = ref _marks[idx];
                    if (!live.Casting && (_targets[lane] == 0 || mark.TargetId != _targets[lane]))
                        continue;
                    var pos = live.Casting ? live.Position : mark.Position;
                    var end = live.EndSec > 0f ? live.EndSec : _first + step * 3.6f;
                    if (end + 0.3f < world.NowSec)
                        continue;
                    var future = step > _steps[lane];
                    var id = (step == 0 ? 50699u : 50701u) + (uint)lane;
                    if (!live.Casting && !live.Resolved && end > world.NowSec)
                    {
                        var circle = HazardSpec.Circle(pos, 15f, MathF.Max(world.NowSec, end - 0.35f), end, id: id + (uint)step * 100u, actionId: id);
                        if (future)
                            sink.SubmitFutureHazard(in circle);
                        else
                            sink.SubmitHazard(in circle);
                    }
                    var actorId = lane == 0 ? 0x4C1Fu : 0x4C20u;
                    var hit = lane == 0 ? 47714u : 47715u;
                    foreach (ref readonly var actor in world.Actors)
                    {
                        if (actor.DataId != actorId || actor.IsDead || Vector2.DistanceSquared(actor.PosXZ, pos) > 225f ||
                            Array.IndexOf(_spent, actor.EntityId, 0, _spentCount) >= 0)
                            continue;
                        var cone = HazardSpec.Cone(actor.PosXZ, actor.FacingRad, 45f, MathF.PI / 6f,
                            MathF.Max(world.NowSec, end - 0.2f), end + 0.3f, ownerEntityId: actor.EntityId, id: hit + (uint)step * 100u, actionId: hit);
                        if (future)
                            sink.SubmitFutureHazard(in cone);
                        else
                            sink.SubmitHazard(in cone);
                    }
                }
            }
        }
    }

    private sealed class FTME2SwordDancerModule : EncounterModule
    {
        public FTME2SwordDancerModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(600f, 704f), 24f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/ForkedTowerMagic/Extreme/FTME2SwordDancer/FTME2SwordDancer.cs
            ActivatePersistentComponent(new CycloswordComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49621u, HazardShape.Rect, 24f, 3.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49622u, HazardShape.Rect, 48f, 3.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50527u, HazardShape.Rect, 11.5f, 3.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50528u, HazardShape.Rect, 21.5f, 3.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49674u, HazardShape.Rect, 30f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49635u, HazardShape.DonutSector, 14f, 9f, 0.785f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49637u, HazardShape.DonutSector, 24f, 19f, 0.785f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50064u, HazardShape.DonutSector, 24f, 19f, 0.785f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49636u, HazardShape.DonutSector, 19f, 14f, 0.785f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49639u, HazardShape.DonutSector, 19f, 14f, 0.785f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50063u, HazardShape.DonutSector, 19f, 14f, 0.785f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49645u, HazardShape.Rect, 48f, 48f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49655u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49648u, HazardShape.Donut, 60f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49649u, HazardShape.Donut, 60f, 15f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49650u, HazardShape.Donut, 60f, 20f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49651u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49652u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49653u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49672u, HazardShape.Rect, 60f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49661u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new Knockback(this, 49660u, 26f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 49675u, StatusId = 0u, Severity = 3, HintCode = "raidwide" }
            ]));
        }
    }

    private sealed class CycloswordComponent(EncounterModule module) : EncounterComponent(module)
    {
        private struct Sword
        {
            public ulong Owner;
            public Vector2 Position;
            public uint Action;
            public float End;
            public bool Second;
            public bool Casting;
        }

        private readonly Sword[] _swords = new Sword[3];
        private int _phase;
        private int _count;
        private float _phaseStart;

        public override void Reset()
        {
            _phase = 0;
            _count = 0;
            _phaseStart = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(49646u);

        private int Find(ulong owner)
        {
            for (var i = 0; i < _count; ++i)
                if (_swords[i].Owner == owner)
                    return i;
            return -1;
        }

        private static uint ResolveModel(ushort state) => state switch
        {
            0 => 49648u, 4 => 49649u, 5 => 49650u,
            6 => 49651u, 7 => 49652u, 31 => 49653u,
            _ => 0u
        };

        private static uint Opposite(uint id) => id >= 49651u ? id - 3u : id + 3u;

        private void StartSequence(float nowSec)
        {
            if (_phase > 0 && nowSec - _phaseStart < 30f)
                return;
            ++_phase;
            _phaseStart = nowSec;
            _count = 0;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.DataId != 0x4D81u || status.StatusId != 3558u)
                return;
            StartSequence(nowSec);
            if (Find(actor.EntityId) >= 0 || _count == _swords.Length)
                return;
            var delay = _phase switch { 1 => 12.3f, 2 => 16.3f, _ => 16.3f + _count };
            _swords[_count++] = new Sword
            {
                Owner = actor.EntityId,
                Position = actor.PosXZ,
                Action = actor.AnimState1 == 1 && actor.AnimState2 == 0 ? ResolveModel(actor.ModelState) : 0u,
                End = nowSec + delay
            };
        }

        public override void OnActorModelStateChanged(in EncounterActor actor, ushort oldState, ushort newState, float nowSec)
        {
            if (actor.DataId != 0x4D81u || actor.AnimState1 != 1 || actor.AnimState2 != 0)
                return;
            var index = Find(actor.EntityId);
            var action = ResolveModel(newState);
            if (index >= 0 && !_swords[index].Second && !_swords[index].Casting && action != 0u)
                _swords[index].Action = action;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 49646u)
                StartSequence(nowSec);
            if (cast.ActionId is < 49648u or > 49653u)
                return;
            var i = Find(caster.EntityId);
            if (i < 0)
                return;
            ref var sword = ref _swords[i];
            sword.Action = cast.ActionId;
            sword.Casting = true;
            sword.Position = caster.PosXZ;
            sword.End = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            => Advance(caster.EntityId, cast.ActionId, nowSec);

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            => Advance(caster.EntityId, cast.ActionId, nowSec);

        private void Advance(ulong owner, uint action, float nowSec)
        {
            if (action is < 49648u or > 49653u)
                return;
            var i = Find(owner);
            if (i < 0 || _swords[i].Action != action)
                return;
            ref var sword = ref _swords[i];
            if (sword.Second)
            {
                _swords[i] = _swords[--_count];
                return;
            }
            sword.Second = true;
            sword.Casting = false;
            sword.Action = Opposite(action);
            sword.End = nowSec + 3.9f;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var earliest = float.MaxValue;
            for (var i = _count - 1; i >= 0; --i)
            {
                ref var sword = ref _swords[i];
                if (sword.Action == 0u && !sword.Casting && world.TryFindActor(sword.Owner, out var live)
                    && live.AnimState1 == 1 && live.AnimState2 == 0)
                    sword.Action = ResolveModel(live.ModelState);
                if (sword.End + 0.6f < world.NowSec)
                {
                    if (sword.Second || sword.Action == 0u || sword.End + 4.5f < world.NowSec)
                    {
                        _swords[i] = _swords[--_count];
                        continue;
                    }
                    Advance(sword.Owner, sword.Action, sword.End);
                }
                if (sword.Action != 0u)
                    earliest = MathF.Min(earliest, sword.End);
            }
            for (var i = 0; i < _count; ++i)
            {
                ref readonly var sword = ref _swords[i];
                if (sword.Action == 0u)
                    continue;
                for (var step = sword.Casting ? 1 : 0; step <= (sword.Second ? 0 : 1); ++step)
                {
                    var action = step == 0 ? sword.Action : Opposite(sword.Action);
                    var radius = 10f + (action - 49648u) % 3u * 5f;
                    var end = MathF.Max(world.NowSec + 0.1f, sword.End + step * 3.9f);
                    var start = MathF.Max(world.NowSec, end - 0.35f);
                    var hazard = action < 49651u
                        ? HazardSpec.Donut(sword.Position, radius, 60f, start, end, ownerEntityId: sword.Owner, id: action, actionId: action)
                        : HazardSpec.Circle(sword.Position, radius, start, end, ownerEntityId: sword.Owner, id: action, actionId: action);
                    if (sword.End + step * 3.9f <= earliest + 0.3f)
                        sink.SubmitHazard(in hazard);
                    else
                        sink.SubmitFutureHazard(in hazard);
                }
            }
        }
    }

    private sealed class FTME3NecrophobiaModule : EncounterModule
    {
        public FTME3NecrophobiaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 800f), 24f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/ForkedTowerMagic/Extreme/FTME3Necrophobia/FTME3Necrophobia.cs
            ActivatePersistentComponent(new ThreeGravesComponent(this));
            ActivatePersistentComponent(new FertileGroundComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47490u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47494u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47521u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47510u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47491u, HazardShape.Cross, 45f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47495u, HazardShape.Cross, 45f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47522u, HazardShape.Cross, 45f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47511u, HazardShape.Cross, 45f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47493u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47497u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50358u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47513u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47504u, HazardShape.Rect, 30f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47502u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47500u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47501u, HazardShape.Rect, 10f, 30f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47509u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47482u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 47505u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" }
            ]));
        }
    }

    private sealed class ThreeGravesComponent(EncounterModule module) : EncounterComponent(module)
    {
        private readonly TimedHazard[] _heads = new TimedHazard[8];
        private readonly byte[] _confirmed = new byte[8];
        private readonly float[] _activation = new float[3];
        private int _count;
        private int _order;

        public override void Reset()
        {
            _count = 0;
            _order = 0;
            Array.Clear(_activation);
            Array.Clear(_confirmed);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(47486u);
            sink.RegisterOwnedActionId(47506u);
            sink.RegisterOwnedTetherId(400u);
            sink.RegisterOwnedTetherId(401u);
            sink.RegisterOwnedTetherId(402u);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (source.DataId != 0x4BE8u || tether.TetherId is < 400u or > 402u)
                return;
            ResetExpiredRound(nowSec);
            var i = 0;
            while (i < _count && _heads[i].OwnerId != source.EntityId)
                ++i;
            if (i == _heads.Length)
                return;
            _heads[i] = new TimedHazard
            {
                OwnerId = source.EntityId, Id = tether.TetherId - 400u,
                OriginXZ = source.PosXZ, FacingRad = source.FacingRad
            };
            if (i == _count)
                ++_count;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != 2552u || status.ExtraParam is < 0x45A or > 0x45C)
                return;
            ResetExpiredRound(nowSec);
            var index = status.ExtraParam - 0x45A;
            if (_activation[index] == 0f)
                _activation[index] = nowSec + 8.9f + 4.5f * _order++;
        }

        private void ResetExpiredRound(float nowSec)
        {
            // A repeated element must not advance the order while another wave is pending.
            if (_order != 0 && _activation[0] <= nowSec && _activation[1] <= nowSec && _activation[2] <= nowSec)
                Reset();
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 47486u)
                Reset();
            // Replace only the head or ray that has begun its short cast.
            var index = cast.ActionId switch { 47510u => 0, 47511u => 1, 47513u => 2, _ => -1 };
            if (index < 0)
                return;
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = 0; i < _count; ++i)
            {
                ref readonly var head = ref _heads[i];
                if (head.Id != index || (head.OwnerId != caster.EntityId && Vector2.DistanceSquared(head.OriginXZ, pos) > 4f))
                    continue;
                var ray = index == 2 ? (int)MathF.Round(cast.RotationRad * 2f / MathF.PI - 0.5f) & 3 : 0;
                _confirmed[i] |= (byte)(1 << ray);
                break;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var earliest = float.MaxValue;
            for (var i = 0; i < 3; ++i)
                if (_activation[i] > world.NowSec)
                    earliest = MathF.Min(earliest, _activation[i]);
            for (var i = 0; i < _count; ++i)
            {
                ref var head = ref _heads[i];
                var end = _activation[head.Id];
                if (end <= world.NowSec || _confirmed[i] == (head.Id == 2u ? 15 : 1))
                    continue;
                var start = MathF.Max(world.NowSec, end - 0.35f);
                if (world.TryFindActor(head.OwnerId, out var actor))
                {
                    head.OriginXZ = actor.PosXZ;
                    head.FacingRad = actor.FacingRad;
                }
                var pos = head.OriginXZ;
                var id = 475100u + (uint)i * 4u;
                for (var j = 0; j < (head.Id == 2u ? 4 : 1); ++j)
                {
                    if ((_confirmed[i] & (1 << j)) != 0)
                        continue;
                    var hazard = head.Id switch
                    {
                        0u => HazardSpec.Circle(pos, 18f, start, end, ownerEntityId: head.OwnerId, id: id, actionId: 47510u),
                        1u => HazardSpec.Cross(pos, head.FacingRad, 45f, 7.5f, start, end, ownerEntityId: head.OwnerId, id: id, actionId: 47511u),
                        _ => HazardSpec.Cone(pos, (1 + 2 * j) * MathF.PI / 4f, 60f, MathF.PI / 8f, start, end,
                            ownerEntityId: head.OwnerId, id: id + (uint)j, actionId: 47513u)
                    };
                    if (end == earliest)
                        sink.SubmitHazard(in hazard);
                    else
                        sink.SubmitFutureHazard(in hazard);
                }
            }
        }
    }

    private sealed class FertileGroundComponent(EncounterModule module) : EncounterComponent(module)
    {
        private readonly TimedHazard[] _sides = new TimedHazard[8];
        private int _count;
        private int _next;
        private float _lastHit;

        public override void Reset()
        {
            _count = 0;
            _next = 0;
            _lastHit = -1f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(47514u);
            sink.RegisterOwnedActionId(47517u);
            sink.RegisterOwnedActionId(47518u);
            sink.RegisterOwnedActionId(47519u);
            sink.RegisterOwnedActionId(47520u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 47514u)
                Reset();
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.DataId != 0x4BE8u || status.StatusId != 2552u || status.ExtraParam is not (0x45D or 0x45E) || _count == _sides.Length)
                return;
            for (var i = 0; i < _count; ++i)
                if (_sides[i].OwnerId == actor.EntityId)
                    return;
            var angle = MechanicsMath.FacingBetween(actor.PosXZ, Module.CurrentBounds.CenterXZ);
            var eighth = MathF.PI / 4f;
            _sides[_count] = new TimedHazard
            {
                OwnerId = actor.EntityId,
                FacingRad = MathF.Round(angle / eighth) * eighth + (status.ExtraParam == 0x45D ? 2f : -2f) * eighth,
                ActivationSec = nowSec + 13.7f + 4.7f * _count
            };
            ++_count;
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (_next < _count && status.StatusId == 2552u && _sides[_next].OwnerId == actor.EntityId)
                _sides[_next].ActivationSec = nowSec + 0.2f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            // Dread and Panic can each generate several effects for one snapshot.
            if (cast.ActionId is >= 47517u and <= 47520u && _next < _count && nowSec - _lastHit > 0.8f)
            {
                ++_next;
                _lastHit = nowSec;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            while (_next < _count && _sides[_next].ActivationSec + 0.8f < world.NowSec)
                ++_next;
            if (_next >= _count)
                return;
            var dread = world.HasStatus(world.Player.EntityId, 5136u);
            var panic = world.HasStatus(world.Player.EntityId, 5137u);
            if (dread == panic)
                return;
            ref readonly var side = ref _sides[_next];
            var facing = MechanicsMath.NormalizeSignedAngle(side.FacingRad + (panic ? MathF.PI : 0f));
            var action = dread ? 47517u : 47518u;
            var spec = HazardSpec.Rect(Module.CurrentBounds.CenterXZ, facing, 30f, 40f,
                MathF.Max(world.NowSec, side.ActivationSec - 0.35f), MathF.Max(world.NowSec + 0.1f, side.ActivationSec),
                ownerEntityId: side.OwnerId, id: action, actionId: action);
            sink.SubmitHazard(in spec);
        }
    }

    private sealed class FTME4IndexModule : EncounterModule
    {
        private static readonly Vector2 Center = new(0f, -628f);

        private static ArenaBoundsSpec BuildInitialArena()
        {
            Span<ArenaCutout> holes =
            [
                ArenaCutout.Circle(Center, 5.2f),
                ArenaCutout.Circle(new Vector2(-21.2f, -628f), 1.8f),
                ArenaCutout.Circle(new Vector2(21.2f, -628f), 1.8f),
                ArenaCutout.Circle(new Vector2(0f, -649.2f), 1.8f),
                ArenaCutout.Circle(new Vector2(0f, -606.8f), 1.8f)
            ];
            return ArenaBoundsSpec.Circle(Center, 28f).WithCutouts(holes);
        }

        public FTME4IndexModule()
            : base(BuildInitialArena())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/ForkedTowerMagic/Extreme/FTME4Index/FTME4Index.cs
            ActivatePersistentComponent(new IndexPredictComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48913u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48423u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48912u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48422u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48915u, HazardShape.Cone, 30f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48914u, HazardShape.Cone, 30f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48452u, HazardShape.Donut, 15f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48451u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48445u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48450u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48455u, HazardShape.Rect, 15f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48916u, HazardShape.Rect, 15f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 344u, 6f, durationSec: 5.1f, clearActionId: 48458u));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 466u, 6f, durationSec: 5.1f, clearActionId: 48459u));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 48415u, StatusId = 0u, Severity = 3, HintCode = "raidwide" }
            ]));
        }
    }

    private sealed class IndexPredictComponent(EncounterModule module) : EncounterComponent(module)
    {
        private readonly TimedHazard[] _predictions = new TimedHazard[8];
        private int _count;

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(48412u);

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.DataId != 0x4B6Bu || status.StatusId != 2552u || status.ExtraParam is not (0x44C or 0x44D))
                return;
            var center = Module.CurrentBounds.CenterXZ;
            if (Vector2.DistanceSquared(actor.PosXZ, center) < 0.01f)
                return;
            Remove(actor.EntityId);
            if (_count == _predictions.Length)
                return;
            var heading = MechanicsMath.FacingBetween(center, actor.PosXZ) - MathF.PI / 3f;
            _predictions[_count++] = new TimedHazard
            {
                OwnerId = actor.EntityId,
                Id = status.ExtraParam == 0x44C ? 48452u : 48451u,
                OriginXZ = center + MechanicsMath.DirectionFromFacing(heading) * 15.5f,
                ActivationSec = nowSec + 9.8f
            };
        }

        private void Remove(ulong owner)
        {
            for (var i = 0; i < _count; ++i)
                if (_predictions[i].OwnerId == owner)
                {
                    _predictions[i] = _predictions[--_count];
                    break;
                }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 48451u or 48452u)
                Remove(caster.EntityId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 48451u or 48452u)
                Remove(caster.EntityId);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = _count - 1; i >= 0; --i)
            {
                ref readonly var p = ref _predictions[i];
                if (p.ActivationSec < world.NowSec)
                {
                    _predictions[i] = _predictions[--_count];
                    continue;
                }
                var start = MathF.Max(world.NowSec, p.ActivationSec - 0.35f);
                var spec = p.Id == 48452u
                    ? HazardSpec.Donut(p.OriginXZ, 4f, 15f, start, p.ActivationSec, ownerEntityId: p.OwnerId, id: p.Id, actionId: p.Id)
                    : HazardSpec.Circle(p.OriginXZ, 10f, start, p.ActivationSec, ownerEntityId: p.OwnerId, id: p.Id, actionId: p.Id);
                sink.SubmitHazard(in spec);
            }
        }
    }
}
