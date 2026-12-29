using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E02voidwalker;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 684 for duty 'e02voidwalker' (Territory 850).
/// </summary>
public sealed class E02voidwalkerEncounterScript : EcsEncounterModule
{
    public const string Key = "e02voidwalker";
    public const uint MapTerritoryId = 850u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public E02voidwalkerEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 20f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Raid/E02Voidwalker/E02Voidwalker.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 20f, 0f));
        b.Oid(0x290Cu, 10, isBoss: true);
        b.SimpleAoe(15932u, HazardShape.Donut, 30f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(15931u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 15949u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 15950u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 15942u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 15982u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 10509u, dropActionId: 0u));
        ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 15936u, 6f, durationSec: 5f));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 76u, 8f, durationSec: 5f, clearActionId: 15939u));
        ActivatePersistentComponent(new KnockbackComponent(this, 15941u, 25f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
    }
}
