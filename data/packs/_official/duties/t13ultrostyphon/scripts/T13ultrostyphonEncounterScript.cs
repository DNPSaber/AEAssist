using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T13ultrostyphon;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 81 for duty 't13ultrostyphon' (Territory 142).
/// </summary>
public sealed class T13ultrostyphonEncounterScript : EcsEncounterModule
{
    public const string Key = "t13ultrostyphon";
    public const uint MapTerritoryId = 142u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T13ultrostyphonEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-258.08f, 18.11f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Trial/T13UltrosTyphon/T13UltrosTyphon.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-258.08f, 18.11f), 19.5f));
        b.Oid(0xD27u, 10, isBoss: true);
        b.SimpleAoe(3137u, HazardShape.Cone, 20.2f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(3136u, HazardShape.Rect, 26.2f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(3131u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(3127u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(3126u, HazardShape.Cone, 12.5f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(3134u, HazardShape.Circle, 11.1f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 3133u, HazardShape.Cone, 13.1f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, 3125u, HazardShape.Cone, 12.5f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0xD26u], originAtTarget: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 3122u, 8f));
        ActivatePersistentComponent(new KnockbackComponent(this, 3159u, 5f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 3117u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 3126u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }
}
