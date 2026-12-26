using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P3sphoinix;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 807 for duty 'p3sphoinix' (Territory 1007).
/// </summary>
public sealed class P3sphoinixEncounterScript : EcsEncounterModule
{
    public const string Key = "p3sphoinix";
    public const uint MapTerritoryId = 1007u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P3sphoinixEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Savage/P3SPhoinix/P3S.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x353Fu, 10, isBoss: true);
        b.SimpleAoe(26371u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26370u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26373u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26365u, HazardShape.Rect, 40f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26362u, HazardShape.Donut, 20f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Fireplume / Ashplume / Gloryplume cues and AoEs
        b.SimpleAoe(26303u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 6f);
        b.SimpleAoe(26305u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 2f);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26306u, severity: 2, hintCode: "ashplume_stack");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26308u, severity: 2, hintCode: "ashplume_spread");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26310u, severity: 2, hintCode: "gloryplume_single");
        b.SimpleAoe(26311u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 7f);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26312u, severity: 2, hintCode: "gloryplume_spread");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26314u, severity: 2, hintCode: "gloryplume_multi");
        b.SimpleAoe(26315u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 7f);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26316u, severity: 2, hintCode: "gloryplume_stack");
        // Devouring Brand center cross (range 40 width 10 -> halfWidth 5)
        b.SimpleAoe(28035u, HazardShape.Cross, 40f, 5f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 20f);
        // Ashen Eye (range 60 90-deg cone -> halfAngle 0.785 rad) and Fireglide (range 50 width 6 -> halfWidth 3)
        b.SimpleAoe(26342u, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 4f);
        b.SimpleAoe(26348u, HazardShape.Rect, 50f, 3f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 3f);
        // Trail of Condemnation center cue
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26363u, severity: 2, hintCode: "trail_of_condemnation_center");
        // Death's Toll status debuff
        b.Status(2762u, 1762); // DeathsToll
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new TetherComponent(this, 26369u, TetherMechanicKind.InterceptTether, distanceYalms: 20f));
        ActivatePersistentComponent(new TetherComponent(this, 89u, TetherMechanicKind.InterceptTether, distanceYalms: 20f));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3545u], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3541u], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3543u], priority: 10));
        ActivatePersistentComponent(new KnockbackComponent(this, 26361u, 17f, isRadial: true, ignoreImmunity: true, isDrawIn: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 26301u, 7f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 26307u, 8f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 26309u, 6f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 26313u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 26317u, 8f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 26366u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 26367u, 6f));
    }
}
