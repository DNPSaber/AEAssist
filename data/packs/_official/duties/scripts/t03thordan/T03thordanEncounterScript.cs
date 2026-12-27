using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T03thordan;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 90 for duty 't03thordan' (Territory 437).
/// </summary>
public sealed class T03thordanEncounterScript : EcsEncounterModule
{
    public const string Key = "t03thordan";
    public const uint MapTerritoryId = 437u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T03thordanEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 24f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Trial/T03Thordan/T03Thordan.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 24f));
        b.Oid(0x1073u, 10, isBoss: true);
        b.SimpleAoe(4231u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4230u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4229u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4228u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4225u, HazardShape.Circle, 38f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4222u, HazardShape.Rect, 54.2f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4213u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4197u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4193u, HazardShape.Cone, 34.5f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4192u, HazardShape.Cone, 34.8f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 4205u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 4198u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1082u, 0x1083u], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1074u, 0x1075u, 0x1076u, 0x1077u, 0x1078u, 0x1079u, 0x107Au, 0x107Bu, 0x107Cu, 0x107Du, 0x107Eu, 0x107Fu], priority: 10));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 21u, 5f, durationSec: 4.1f, clearActionId: 4195u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 6.5f, entityDataId: 2004777u, dropActionId: 0u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 29u, 6f, durationSec: 2.8f, clearActionId: 4234u));
        ActivatePersistentComponent(new TetherComponent(this, 9u, TetherMechanicKind.Chains, distanceYalms: 20f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 6f, actionId: 4223u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new TowerComponent(this, 4215u, defaultRadiusYalms: 2f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new Gaze(this, 4201u, invertLookAt: false));
        ActivatePersistentComponent(new CleaveComponent(this, 4190u, HazardShape.Cone, 11.8f, 0.785f, originAtTarget: false));
    }
}
