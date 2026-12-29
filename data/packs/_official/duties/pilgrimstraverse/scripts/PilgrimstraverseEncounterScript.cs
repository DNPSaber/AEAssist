using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Pilgrimstraverse;

/// <summary>
/// Generated from BossModReborn CFC 1032 for duty 'pilgrimstraverse' (Territory 1281).
/// </summary>
public sealed class PilgrimstraverseEncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "pilgrimstraverse";
    public const uint MapTerritoryId = 1281u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public PilgrimstraverseEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-300f, -300f), 19.5f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Dawntrail/DeepDungeon/PilgrimsTraverse/DD10OrnamentalLeafman.cs
        // Arena is a 36-gon circle approximation of radius 19.5 centered at (-300, -300).
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x460Eu], priority: 10, reasonCode: "focus_shrublet"));
        ActivatePersistentComponent(new LeafmashComponent(this));
        ActivatePersistentComponent(new LittleLeafmashComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 44855u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 44854u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
    }

    private sealed class LeafmashComponent : EncounterComponent
    {
        private const uint AidTelegraph = 44058u;
        private const uint AidLeafmash = 44057u;
        private const float Radius = 14f;
        private const int MaxEntries = 8;

        private struct Entry
        {
            public uint HazardId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;
        private uint _nextSeq = 1u;

        public LeafmashComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTelegraph);
            sink.RegisterOwnedActionId(AidLeafmash);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidTelegraph || _count >= MaxEntries)
                return;

            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var delay = MathF.Max(1f, 8.9f - (0.3f * _count));
            _entries[_count++] = new Entry
            {
                HazardId = AidLeafmash ^ (_nextSeq++ * 2654435761u),
                OriginXZ = pos,
                StartSec = nowSec,
                EndSec = nowSec + delay
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count > 0 && cast.ActionId == AidLeafmash)
            {
                var remaining = _count - 1;
                if (remaining > 0)
                    Array.Copy(_entries, 1, _entries, 0, remaining);
                _entries[--_count] = default;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 1f)
                {
                    var remaining = _count - i - 1;
                    if (remaining > 0)
                        Array.Copy(_entries, i + 1, _entries, i, remaining);
                    _entries[--_count] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var max = _count > 3 ? 3 : _count;
            for (var i = 0; i < max; i++)
            {
                ref readonly var e = ref _entries[i];
                var weight = i == 0 && _count > 1 ? 2.5f : 1f;
                sink.SubmitHazard(HazardSpec.Circle(e.OriginXZ, Radius, e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: weight, actionId: AidLeafmash));
            }
        }
    }

    private sealed class LittleLeafmashComponent : EncounterComponent
    {
        private const uint OidStrikingShrublet = 0x460Eu;
        private const uint AidLeafmashVisual2 = 44055u;
        private const float SpreadRadius = 5f;

        private bool _active;
        private bool _addsSeen;

        public LittleLeafmashComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _addsSeen = false;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidLeafmashVisual2)
            {
                _active = true;
                _addsSeen = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;

            var anyTargetableAlive = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId == OidStrikingShrublet && actor.IsTargetable && !actor.IsDead)
                {
                    anyTargetableAlive = true;
                    break;
                }
            }

            if (anyTargetableAlive)
            {
                _addsSeen = true;
            }
            else if (_addsSeen)
            {
                _active = false;
                _addsSeen = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || !_addsSeen)
                return;

            var selfId = world.Player.EntityId;
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var member = ref world.Party[i];
                if (member.IsDead || member.EntityId == selfId)
                    continue;

                var id = AidLeafmashVisual2 ^ unchecked((uint)member.EntityId);
                sink.SubmitHazard(HazardSpec.Circle(
                    member.PosXZ, SpreadRadius, world.NowSec, world.NowSec + 1f,
                    HazardCertainty.AllyOwnedDynamic, member.EntityId, id, dangerWeight: 2f, actionId: AidLeafmashVisual2));
            }
        }
    }
}
