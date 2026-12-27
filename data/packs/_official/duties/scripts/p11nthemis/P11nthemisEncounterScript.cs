using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P11nthemis;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 940 for duty 'p11nthemis' (Territory 1151).
/// </summary>
public sealed class P11nthemisEncounterScript : EcsEncounterModule
{
    public const string Key = "p11nthemis";
    public const uint MapTerritoryId = 1151u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P11nthemisEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Raid/P11NThemis/P11NThemis.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x3EECu, 10, isBoss: true);
        b.SimpleAoe(34598u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33214u, HazardShape.Donut, 50f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33213u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34548u, HazardShape.Donut, 50f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34547u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 33253u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 33252u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33250u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33223u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 33249u, 6f));
        ActivatePersistentComponent(new KnockbackComponent(this, 33275u, 11f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 33274u, 11f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }
}
