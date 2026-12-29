using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon602;

/// <summary>
/// Generated from BossModReborn CFC 213 for duty 'deepdungeon_602' (Territory 602).
/// </summary>
public sealed class Deepdungeon602EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_602";
    public const uint MapTerritoryId = 602u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Deepdungeon602EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-300f, -236f), 24f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Heavensward/DeepDungeon/DD150Tisiphone.cs
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7109u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7150u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7177u, HazardShape.Rect, 42f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7113u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7148u, HazardShape.Cone, 7f, 0.7853982f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7112u, HazardShape.Rect, 57.3f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7108u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new BossAddsComponent(this));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 7110u, StatusId = 0u, Severity = 4, HintCode = "fatal_allure" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 7153u, StatusId = 0u, Severity = 4, HintCode = "blood_rain" },
        ]));
    }

    private sealed class BossAddsComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint BossDataId = 0x181Cu;
        private const uint FanaticZombieDataId = 0x18EDu;

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var isRangedOrHealer = world.Player.Role is JobRole.RangedDps or JobRole.MagicDps or JobRole.Healer;
            var targetMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
            var actors = world.Actors;

            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var actor = ref actors[i];
                if (actor.IsDead || !actor.IsTargetable || !actor.IsHostile)
                    continue;

                if (actor.DataId == BossDataId)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = actor.EntityId,
                        DataId = actor.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = isRangedOrHealer ? 5 : 1,
                        ReasonCode = "boss"
                    });
                }
                else if (actor.DataId == FanaticZombieDataId)
                {
                    if (isRangedOrHealer)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            actor.PosXZ, 3f, world.NowSec, world.NowSec + 0.5f,
                            certainty: HazardCertainty.DeterministicStatic, ownerEntityId: actor.EntityId,
                            id: 7107100u ^ unchecked((uint)actor.EntityId), dangerWeight: 1.5f, targetPartyMask: targetMask));
                        sink.SubmitHazard(HazardSpec.Circle(
                            actor.PosXZ, 8f, world.NowSec + 5f, world.NowSec + 5.5f,
                            certainty: HazardCertainty.DeterministicStatic, ownerEntityId: actor.EntityId,
                            id: 7107200u ^ unchecked((uint)actor.EntityId), dangerWeight: 1.0f, targetPartyMask: targetMask));
                    }
                    else
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = actor.EntityId,
                            DataId = actor.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 5,
                            ReasonCode = "focus_zombie"
                        });
                    }
                }
            }
        }
    }
}
