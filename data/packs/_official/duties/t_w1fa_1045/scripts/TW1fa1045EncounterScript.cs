using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.TW1fa1045;

/// <summary>
/// Generated from BossModReborn CFC 56 for duty 't_w1fa_1045' (Territory 1045).
/// </summary>
public sealed class TW1fa1045EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t_w1fa_1045";
    public const uint MapTerritoryId = 1045u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public TW1fa1045EncounterScript()
        // Source: data/duties/flows/1045.flow.json (boss_1, DataId 207)
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 19.5f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: RealmReborn/Trial/T01IfritN/T01IfritN.cs
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0xD0u], priority: 20, reasonCode: "infernal_nail"));
        ActivatePersistentComponent(new NailEnrageHintComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 734u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 733u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new CleaveComponent(this, 453u, HazardShape.Cone, 16f, 1.047f, activeOnlyDuringCast: true));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 454u, StatusId = 0u, Severity = 3, HintCode = "vulcan_burst" },
        ]));
    }

    /// <summary>Emits a soft raidwide/enrage hint countdown when the Infernal Nail becomes targetable.</summary>
    private sealed class NailEnrageHintComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint NailDataId = 0xD0u;
        private float _enrageAtSec;

        public override void Reset() => _enrageAtSec = 0f;

        public override void Update(in EncounterWorldView world)
        {
            var alive = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == NailDataId && a.IsTargetable && !a.IsDead)
                {
                    alive = true;
                    break;
                }
            }

            if (alive && _enrageAtSec <= 0f)
                _enrageAtSec = world.NowSec + 35f;
            else if (!alive)
                _enrageAtSec = 0f;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_enrageAtSec <= 0f)
                return;
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Raidwide,
                ActionOrStatusId = 458u,
                TriggerAtSec = _enrageAtSec,
                Severity = 5,
                HintCode = "nail_enrage"
            });
        }
    }
}
