using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex6byakko;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 291 for duty 'ex6byakko' (Territory 758).
/// </summary>
public sealed class Ex6byakkoEncounterScript : EcsEncounterModule
{
    public const string Key = "ex6byakko";
    public const uint MapTerritoryId = 758u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex6byakkoEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Extreme/Ex6Byakko/Ex6Byakko.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 19.5f));
        b.Oid(0x20F3u, 10, isBoss: true);
        b.SimpleAoe(10205u, HazardShape.Donut, 25f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10201u, HazardShape.Rect, 54.3f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10206u, HazardShape.Rect, 54.75f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10228u, HazardShape.Donut, 25f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10225u, HazardShape.Rect, 44.75f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10203u, HazardShape.Cone, 28.3f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 2f, entityDataId: 8437u, dropActionId: 0u, moveHintLength: 2f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 3f, 0f, actionId: 10202u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 4u, 4f, durationSec: 5.1f, clearActionId: 9821u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2002601u, dropActionId: 0u));
        ActivatePersistentComponent(new CleaveComponent(this, 10207u, HazardShape.Cone, 17.75f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x20F4u], originAtTarget: false));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 87u, 15f, durationSec: 5.1f, clearActionId: 10234u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 10216u, iconId: 101u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new VoidzoneComponent(this, 12f, entityDataId: 2009431u, dropActionId: 0u));
    }
}
