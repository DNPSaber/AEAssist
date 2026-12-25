using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon597;

/// <summary>
/// Generated from BossModReborn CFC 208 for duty 'deepdungeon_597' (Territory 597).
/// </summary>
public sealed class Deepdungeon597EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_597";
    public const uint MapTerritoryId = 597u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Deepdungeon597EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(300f, 300f), 24.28f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Heavensward/DeepDungeon/DD100NybethObdilord.cs
        ActivatePersistentComponent(new SimpleAoeComponent(this, 6874u, HazardShape.Rect, 52.4f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 6875u, HazardShape.Cone, 47.4f, 1.0471976f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x180Au, 0x1809u, 0x180Bu], priority: 10));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 6878u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 6872u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Mitigation, ActionId = 6876u, StatusId = 0u, Severity = 2, HintCode = "summon_darkness" },
        ]));
        ActivatePersistentComponent(new WordOfPainComponent(this));
    }

    private sealed class WordOfPainComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint SummonDarknessActionId = 6876u;
        private const uint AbyssActionId = 6872u;
        private const uint WordOfPainActionId = 6873u;

        private int _summons;
        private float _activationSec;

        public override void Reset()
        {
            _summons = 0;
            _activationSec = 0f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == SummonDarknessActionId)
                _activationSec = 0f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case SummonDarknessActionId:
                    _activationSec = ++_summons == 2 ? nowSec + 6.2f : 0f;
                    break;
                case AbyssActionId when _summons >= 2:
                    _activationSec = nowSec + (_summons == 2 ? 9.2f : 4.2f);
                    break;
                case WordOfPainActionId:
                    _activationSec = _summons == 2 ? nowSec + 22.3f : 0f;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_activationSec > 0f && world.NowSec > _activationSec + 1f)
                _activationSec = 0f;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_activationSec <= 0f)
                return;

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Raidwide,
                SourceEntityId = world.HasPrimaryBoss ? world.PrimaryBoss.EntityId : 0UL,
                TargetPartyMask = PartyBitMask.All8,
                ActionOrStatusId = WordOfPainActionId,
                TriggerAtSec = _activationSec,
                Severity = 3,
                HintCode = "word_of_pain"
            });
        }
    }
}
