using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon775;

/// <summary>
/// Generated from BossModReborn CFC 548 for duty 'deepdungeon_775' (Territory 775).
/// </summary>
public sealed class Deepdungeon775EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_775";
    public const uint MapTerritoryId = 775u;

    private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
        new Vector2(-300f, -300f),
        25f,
        0f,
        [ArenaCutout.Rect(new Vector2(-299.839f, -325.43f), 20f, 1.25f)]);

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Deepdungeon775EncounterScript()
        : base(DefaultArena)
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Stormblood/DeepDungeon/DD90Onra.cs
        ActivatePersistentComponent(new SubductionComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 12215u, HazardShape.Rect, 63f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 12216u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 12212u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 12213u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 12214u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
        ]));
    }

    private sealed class SubductionComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint SandSphereDataId = 0x2413u;
        private const uint SubductionActionId = 12210u;
        private const int MaxSpheres = 8;
        private const float RadiusYalms = 9f;
        private const float MatchDistSq = 0.01f;

        private struct SphereAoe
        {
            public uint HazardId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
            public int HitCount;
        }

        private readonly SphereAoe[] _aoes = new SphereAoe[MaxSpheres];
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
            sink.RegisterOwnedActionId(SubductionActionId);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != SandSphereDataId || _count >= MaxSpheres)
                return;
            _aoes[_count++] = new SphereAoe
            {
                HazardId = SubductionActionId ^ (_nextSeq++ * 2654435761u),
                OriginXZ = actor.PosXZ,
                StartSec = nowSec,
                EndSec = nowSec + 3.2f,
                HitCount = 0
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != SubductionActionId)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (Vector2.DistanceSquared(_aoes[i].OriginXZ, caster.PosXZ) <= MatchDistSq)
                {
                    if (++_aoes[i].HitCount >= 3)
                        RemoveAt(i);
                    else
                        _aoes[i].EndSec = nowSec + 3.2f;
                    return;
                }
            }
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != SandSphereDataId)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (Vector2.DistanceSquared(_aoes[i].OriginXZ, actor.PosXZ) <= MatchDistSq)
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
                sink.SubmitHazard(HazardSpec.Circle(a.OriginXZ, RadiusYalms, a.StartSec, a.EndSec, id: a.HazardId, dangerWeight: 1.5f, actionId: SubductionActionId));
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
