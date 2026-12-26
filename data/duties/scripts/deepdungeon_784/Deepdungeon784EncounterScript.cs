using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon784;

/// <summary>
/// Generated from BossModReborn CFC 547 for duty 'deepdungeon_784' (Territory 784).
/// </summary>
public sealed class Deepdungeon784EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_784";
    public const uint MapTerritoryId = 784u;

    private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
        new Vector2(-300f, -300f),
        24.5f,
        0f,
        [ArenaCutout.Rect(new Vector2(-299.839f, -325.43f), 20f, 1.25f)]);

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Deepdungeon784EncounterScript()
        : base(DefaultArena)
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Stormblood/DeepDungeon/DD80Kajigakaka.cs
        ActivatePersistentComponent(new SphereShatterComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 11989u, HazardShape.Rect, 82f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 11990u, HazardShape.Circle, 6.5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 11985u, HazardShape.Cone, 12.5f, 1.0471976f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 11987u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
        ]));
    }

    private sealed class SphereShatterComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint IceBoulderDataId = 0x23EDu;
        private const uint SphereShatterActionId = 11992u;
        private const int MaxBoulders = 16;
        private const float RadiusYalms = 8f;

        private struct BoulderAoe
        {
            public ulong EntityId;
            public uint HazardId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly BoulderAoe[] _aoes = new BoulderAoe[MaxBoulders];
        private int _count;
        private uint _nextSeq = 1u;

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(SphereShatterActionId);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != IceBoulderDataId || _count >= MaxBoulders)
                return;
            _aoes[_count++] = new BoulderAoe
            {
                EntityId = actor.EntityId,
                HazardId = SphereShatterActionId ^ (_nextSeq++ * 2654435761u),
                OriginXZ = actor.PosXZ,
                StartSec = nowSec,
                EndSec = nowSec + 8.5f
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != SphereShatterActionId)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_aoes[i].EntityId == caster.EntityId)
                {
                    RemoveAt(i);
                    return;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var a = ref _aoes[i];
                sink.SubmitHazard(HazardSpec.Circle(a.OriginXZ, RadiusYalms, a.StartSec, a.EndSec, ownerEntityId: a.EntityId, id: a.HazardId, dangerWeight: 1.5f, actionId: SphereShatterActionId));
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_aoes, index + 1, _aoes, index, remaining);
            _aoes[--_count] = default;
        }
    }
}
