using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E09cloudofdarkness;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 749 for duty 'e09cloudofdarkness' (Territory 942).
/// </summary>
public sealed class E09cloudofdarknessEncounterScript : EcsEncounterModule
{
    public const string Key = "e09cloudofdarkness";
    public const uint MapTerritoryId = 942u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public E09cloudofdarknessEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Raid/E09CloudOfDarkness/E09CloudOfDarkness.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x3056u, 10, isBoss: true);
        b.SimpleAoe(21979u, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21980u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21990u, HazardShape.Cone, 22f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21985u, HazardShape.Cone, 45f, 1.134f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21991u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(23295u, HazardShape.Cone, 45f, 1.134f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21027u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21028u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 20821u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 20386u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 20422u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 21997u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3058u], priority: 10));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 12377u, dropActionId: 0u));
        ActivatePersistentComponent(new KnockbackComponent(this, 21982u, 12f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 4f, actionId: 21995u, iconId: 0u, tetherId: 0u, isTankBuster: false));
    }
}
