using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A11ncruisechaser;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 188 for duty 'a11ncruisechaser' (Territory 582).
/// </summary>
public sealed class A11ncruisechaserEncounterScript : EcsEncounterModule
{
    public const string Key = "a11ncruisechaser";
    public const uint MapTerritoryId = 582u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A11ncruisechaserEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 52f), 20.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Raid/A11NCruiseChaser/A11NCruiseChaser.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 52f), 20.5f));
        b.Oid(0x17A5u, 10, isBoss: true);
        b.SimpleAoe(6752u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6749u, HazardShape.Cone, 10f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6750u, HazardShape.Cone, 10f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6748u, HazardShape.Rect, 45.6f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6741u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6739u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6735u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6727u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 6829u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 6681u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new LineOfSightAoeComponent(this, 6744u, 50f, [0x17AAu], mode: LineOfSightMode.Radial));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x17A7u, 0x17D5u], priority: 10));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 55f, 5f, actionId: 6751u, iconId: 41u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 15f, 0f, actionId: 6745u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 90u, 10f, durationSec: 5.2f, clearActionId: 6740u));
    }
}
