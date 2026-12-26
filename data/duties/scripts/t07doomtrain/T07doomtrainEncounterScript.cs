using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T07doomtrain;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1076 for duty 't07doomtrain' (Territory 1307).
/// </summary>
public sealed class T07doomtrainEncounterScript : EcsEncounterModule
{
    public const string Key = "t07doomtrain";
    public const uint MapTerritoryId = 1307u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T07doomtrainEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 10f, 15f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Trial/T07Doomtrain/T07Doomtrain.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 10f, 15f, 0f));
        b.Oid(0x4A30u, 10, isBoss: true);
        b.SimpleAoe(45629u, HazardShape.Rect, 25f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45632u, HazardShape.Rect, 15f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45633u, HazardShape.Rect, 10f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45643u, HazardShape.Cone, 15f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45631u, HazardShape.Rect, 20f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45627u, HazardShape.Rect, 10f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 45624u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 45667u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 45618u, 30f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 45661u, iconId: 343u, tetherId: 0u, isTankBuster: false));
    }
}
