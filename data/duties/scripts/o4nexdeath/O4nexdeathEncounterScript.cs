using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O4nexdeath;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 255 for duty 'o4nexdeath' (Territory 694).
/// </summary>
public sealed class O4nexdeathEncounterScript : EcsEncounterModule
{
    public const string Key = "o4nexdeath";
    public const uint MapTerritoryId = 694u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public O4nexdeathEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Raid/O4NExdeath/O4NExdeath.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x1E77u, 10, isBoss: true);
        b.SimpleAoe(9420u, HazardShape.Cone, 24.2f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.StayMoveStatus(960u, StatusFactPolarity.Pyretic);
        b.StayMoveStatus(3480u, StatusFactPolarity.Pyretic);
        b.SimpleAoe(9409u, HazardShape.Circle, 14.8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9404u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 9415u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 9414u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 9405u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 7802u, dropActionId: 0u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 12f, 0f, actionId: 9411u, iconId: 87u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 9413u, 6f, durationSec: 5.1f));
        ActivatePersistentComponent(new KnockbackComponent(this, 9400u, 11f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 9402u, 4f));
    }
}
