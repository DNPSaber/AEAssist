using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon783;

/// <summary>
/// Generated from BossModReborn CFC 545 for duty 'deepdungeon_783' (Territory 783).
/// </summary>
public sealed class Deepdungeon783EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_783";
    public const uint MapTerritoryId = 783u;

    private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
        new Vector2(-300f, -300f),
        24.5f,
        0f,
        [ArenaCutout.Rect(new Vector2(-299.839f, -325.43f), 20f, 1.25f)]);

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Deepdungeon783EncounterScript()
        : base(DefaultArena)
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Stormblood/DeepDungeon/DD60Suikazura.cs
        ActivatePersistentComponent(new InfiniteAnguishComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 11929u, HazardShape.Rect, 61f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 11926u, HazardShape.Circle, 5.5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 11927u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 11925u, HazardShape.Cone, 10f, 0.7853982f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 11928u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
        ]));
    }

    private sealed class InfiniteAnguishComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint AccursedCaneDataId = 0x23E5u;
        private const uint InfiniteAnguishActionId = 11930u;
        private const int MaxCanes = 16;
        private const float InnerRadius = 6f;
        private const float OuterRadius = 12f;

        private struct CaneAoe
        {
            public ulong EntityId;
            public uint HazardId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly CaneAoe[] _aoes = new CaneAoe[MaxCanes];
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
            sink.RegisterOwnedActionId(InfiniteAnguishActionId);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != AccursedCaneDataId || _count >= MaxCanes)
                return;
            _aoes[_count++] = new CaneAoe
            {
                EntityId = actor.EntityId,
                HazardId = InfiniteAnguishActionId ^ (_nextSeq++ * 2654435761u),
                OriginXZ = actor.PosXZ,
                StartSec = nowSec,
                EndSec = nowSec + 7.9f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != InfiniteAnguishActionId)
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
                sink.SubmitHazard(HazardSpec.Donut(a.OriginXZ, InnerRadius, OuterRadius, a.StartSec, a.EndSec, ownerEntityId: a.EntityId, id: a.HazardId, actionId: InfiniteAnguishActionId, dangerWeight: 1.5f));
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
