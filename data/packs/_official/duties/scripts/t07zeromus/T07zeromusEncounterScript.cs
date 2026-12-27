using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T07zeromus;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 964 for duty 't07zeromus' (Territory 1168).
/// </summary>
public sealed class T07zeromusEncounterScript : EcsEncounterModule
{
    public const string Key = "t07zeromus";
    public const uint MapTerritoryId = 1168u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T07zeromusEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Trial/T07Zeromus/T07Zeromus.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x404Eu, 10, isBoss: true);
        b.SimpleAoe(35637u, HazardShape.Rect, 60f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35635u, HazardShape.Rect, 60f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35634u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35633u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(36134u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(36147u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35601u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.StayMoveStatus(2657u, StatusFactPolarity.Pyretic);
        b.SimpleAoe(35606u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35589u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(36144u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35578u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 35610u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 35575u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 35587u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 35588u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 35609u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new ChasingAoeComponent(this, 36137u, 36131u, 10f, intervalSec: 1.55f, numHits: 3, iconId: 197u, tetherId: 0u, initialDelaySec: 0f, moveDistanceYalms: 2.5f, shape: HazardShape.Circle, param2: 0f));
        ActivatePersistentComponent(new TowerComponent(this, 35603u, defaultRadiusYalms: 5f, defaultMinSoakers: 1, defaultMaxSoakers: 8));
        ActivatePersistentComponent(new VoidzoneComponent(this, 2.2f, entityDataId: 16556u, dropActionId: 0u));
        var wc_35570 = new WildChargeComponent(this, 35570u, 6f, lengthYalms: 60f, iconId: 0u);
        wc_35570.SetPlayerRole(0, WildChargePlayerRole.Target);
        wc_35570.SetPlayerRole(1, WildChargePlayerRole.Share);
        ActivatePersistentComponent(wc_35570);
    }
}
