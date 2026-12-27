using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon773;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 544 for duty 'deepdungeon_773' (Territory 773).
/// </summary>
public sealed class Deepdungeon773EncounterScript : EcsEncounterModule
{
    public const string Key = "deepdungeon_773";
    public const uint MapTerritoryId = 773u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Deepdungeon773EncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/DeepDungeon/DD50Gozu.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x23E9u, 10, isBoss: true);
        b.SimpleAoe(11920u, HazardShape.Rect, 48.45f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11921u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11919u, HazardShape.Cone, 11.45f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 9194u, dropActionId: 0u));
        ActivatePersistentComponent(new Gaze(this, 11922u, invertLookAt: false));
    }
}
