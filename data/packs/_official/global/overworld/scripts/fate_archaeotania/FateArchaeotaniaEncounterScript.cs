using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.FateArchaeotania;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1432 for duty 'fate_archaeotania' (Territory 0).
/// </summary>
public sealed class FateArchaeotaniaEncounterScript : EcsEncounterModule
{
    public const string Key = "fate_archaeotania";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public FateArchaeotaniaEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(279f, 249f), 29f, 29f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/FATE/Archaeotania.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(279f, 249f), 29f, 29f));
        b.Oid(0x27ADu, 10, isBoss: true);
        b.SimpleAoe(17042u, HazardShape.Rect, 13.2f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16456u, HazardShape.Rect, 65f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16455u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16442u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16441u, HazardShape.Rect, 62f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17089u, HazardShape.Rect, 62f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16454u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16447u, HazardShape.Circle, 21f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16448u, HazardShape.Donut, 30f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16445u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2A8Fu], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2A8Eu], priority: 10));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 10162u, dropActionId: 0u));
        ActivatePersistentComponent(new KnockbackComponent(this, 16452u, 48f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
    }
}
