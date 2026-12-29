using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T03endsinger;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 796 for duty 't03endsinger' (Territory 997).
/// </summary>
public sealed class T03endsingerEncounterScript : EcsEncounterModule
{
    public const string Key = "t03endsinger";
    public const uint MapTerritoryId = 997u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T03endsingerEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Trial/T03Endsinger/T03Endsinger.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x34F3u, 10, isBoss: true);
        b.SimpleAoe(24142u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26199u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26619u, HazardShape.Rect, 40f, 14f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26182u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26174u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26175u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26179u, HazardShape.Rect, 40f, 6.5f, 40f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26180u, HazardShape.Rect, 40f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26164u, HazardShape.Rect, 80f, 11f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26158u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26171u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26207u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 27481u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26156u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26242u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26203u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26206u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 26205u, 6f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 26197u, 6f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 26190u, 6f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 26195u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new KnockbackComponent(this, 27754u, 13f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }
}
