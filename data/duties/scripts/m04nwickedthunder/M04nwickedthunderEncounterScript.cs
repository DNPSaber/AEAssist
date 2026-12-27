using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M04nwickedthunder;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 991 for duty 'm04nwickedthunder' (Territory 1231).
/// </summary>
public sealed class M04nwickedthunderEncounterScript : EcsEncounterModule
{
    public const string Key = "m04nwickedthunder";
    public const uint MapTerritoryId = 1231u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M04nwickedthunderEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Raid/M04NWickedThunder/M04NWickedThunder.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x4263u, 10, isBoss: true);
        b.SimpleAoe(37574u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37560u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37575u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 37573u, 6f));
        ActivatePersistentComponent(new StackWithIconComponent(this, 161u, 37569u, 6f, durationSec: 5.4f));
        ActivatePersistentComponent(new StackWithIconComponent(this, 316u, 37571u, 5f, durationSec: 5f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 2.5f, actionId: 37576u, iconId: 0u, tetherId: 0u, isTankBuster: true));
    }
}
