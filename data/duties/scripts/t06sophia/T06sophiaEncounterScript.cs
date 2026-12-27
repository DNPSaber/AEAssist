using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T06sophia;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 183 for duty 't06sophia' (Territory 576).
/// </summary>
public sealed class T06sophiaEncounterScript : EcsEncounterModule
{
    public const string Key = "t06sophia";
    public const uint MapTerritoryId = 576u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T06sophiaEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 15f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Trial/T06Sophia/T06Sophia.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 15f, 0f));
        b.Oid(0x178Au, 10, isBoss: true);
        b.SimpleAoe(6523u, HazardShape.Rect, 20.75f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6792u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6516u, HazardShape.Cone, 20f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6515u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6514u, HazardShape.Donut, 20f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Interrupt, actionId: 6522u, statusId: 0u, severity: 4, hintCode: "interrupt");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 6528u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new DirectionalParryComponent(this, 680u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2007449u, dropActionId: 6524u));
        ActivatePersistentComponent(new Gaze(this, 6521u, invertLookAt: false));
    }
}
