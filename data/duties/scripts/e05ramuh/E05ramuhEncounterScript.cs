using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E05ramuh;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 715 for duty 'e05ramuh' (Territory 902).
/// </summary>
public sealed class E05ramuhEncounterScript : EcsEncounterModule
{
    public const string Key = "e05ramuh";
    public const uint MapTerritoryId = 902u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public E05ramuhEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 19.5f, 14.5f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Raid/E05Ramuh/E05Ramuh.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 19.5f, 14.5f, 0f));
        b.Oid(0x2D02u, 10, isBoss: true);
        b.SimpleAoe(19698u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(19361u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(19351u, HazardShape.Rect, 50f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(19347u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(19343u, HazardShape.Circle, 22f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20026u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 19354u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 19353u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 19363u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 11523u, dropActionId: 0u));
    }
}
