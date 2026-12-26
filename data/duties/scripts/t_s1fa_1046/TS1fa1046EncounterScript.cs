using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.TS1fa1046;

/// <summary>
/// Generated from BossModReborn CFC 57 for duty 't_s1fa_1046' (Territory 1046).
/// </summary>
public sealed class TS1fa1046EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t_s1fa_1046";
    public const uint MapTerritoryId = 1046u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public TS1fa1046EncounterScript()
        // Source: data/duties/flows/1046.flow.json (boss_1, DataId 246)
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: RealmReborn/Trial/T02TitanN/T02TitanN.cs
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x5A4u], priority: 30, reasonCode: "granite_gaol"));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x5E3u], priority: 20, reasonCode: "titans_heart"));
        ActivatePersistentComponent(new HeartEnrageHintComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 973u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 650u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 651u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new CleaveComponent(this, 641u, HazardShape.Cone, 11.25f, 1.047f));
    }

    /// <summary>Emits an enrage countdown hint while Titan's Heart is active.</summary>
    private sealed class HeartEnrageHintComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint HeartDataId = 0x5E3u;
        private float _enrageAtSec;

        public override void Reset() => _enrageAtSec = 0f;

        public override void Update(in EncounterWorldView world)
        {
            var alive = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == HeartDataId && a.IsTargetable && !a.IsDead)
                {
                    alive = true;
                    break;
                }
            }

            if (alive && _enrageAtSec <= 0f)
                _enrageAtSec = world.NowSec + 62f;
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
                ActionOrStatusId = 652u,
                TriggerAtSec = _enrageAtSec,
                Severity = 5,
                HintCode = "heart_enrage"
            });
        }
    }
}
