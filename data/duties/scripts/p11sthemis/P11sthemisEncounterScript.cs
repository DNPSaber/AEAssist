using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P11sthemis;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 941 for duty 'p11sthemis' (Territory 1152).
/// </summary>
public sealed class P11sthemisEncounterScript : EcsEncounterModule
{
    public const string Key = "p11sthemis";
    public const uint MapTerritoryId = 1152u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P11sthemisEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Savage/P11SThemis/P11SThemis.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x3EF2u, 10, isBoss: true);
        b.SimpleAoe(33259u, HazardShape.Donut, 9f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33258u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34697u, HazardShape.Donut, 50f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34696u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Dike multi-hit tankbuster
        b.CombatHint(CombatHintKind.TankBuster, actionId: 33326u, severity: 5, hintCode: "dike_second");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 33327u, severity: 5, hintCode: "dike_primary");
        // Jury Overruling protean lines (range 50 width 8 -> halfWidth 4)
        b.SimpleAoe(33256u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
        b.SimpleAoe(33257u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
        // Upheld Overruling / Ruling (lightburst circle 13, dark perimeter donut 8-50)
        b.CombatHint(CombatHintKind.Raidwide, actionId: 34771u, severity: 3, hintCode: "upheld_overruling_light");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 34772u, severity: 4, hintCode: "upheld_overruling_dark");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 34768u, severity: 3, hintCode: "upheld_ruling_light");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 34769u, severity: 4, hintCode: "upheld_ruling_dark");
        b.SimpleAoe(33270u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 3.5f);
        b.SimpleAoe(33271u, HazardShape.Donut, 50f, 8f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 3.5f);
        b.SimpleAoe(33316u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 3.5f);
        b.SimpleAoe(33317u, HazardShape.Donut, 50f, 8f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 3.5f);
        // Divisive Overruling / Ruling (solo, clone, boss)
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33260u, severity: 2, hintCode: "divisive_solo_light");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33261u, severity: 2, hintCode: "divisive_solo_dark");
        b.SimpleAoe(33262u, HazardShape.Rect, 46f, 8f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 8.2f);
        b.SimpleAoe(33263u, HazardShape.Rect, 46f, 13f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 10.8f);
        b.SimpleAoe(33264u, HazardShape.Rect, 46f, 8f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 10.8f);
        b.SimpleAoe(33265u, HazardShape.Rect, 46f, 8f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 10.8f);
        b.SimpleAoe(33308u, HazardShape.Rect, 46f, 8f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 9.2f);
        b.SimpleAoe(33309u, HazardShape.Rect, 46f, 13f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 12.4f);
        b.SimpleAoe(33310u, HazardShape.Rect, 46f, 8f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 12.4f);
        b.SimpleAoe(33311u, HazardShape.Rect, 46f, 8f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 12.4f);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 34739u, severity: 2, hintCode: "divisive_boss_light");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 34740u, severity: 2, hintCode: "divisive_boss_dark");
        b.SimpleAoe(34741u, HazardShape.Rect, 46f, 8f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 9.7f);
        b.SimpleAoe(34742u, HazardShape.Rect, 46f, 13f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 12.3f);
        b.SimpleAoe(34743u, HazardShape.Rect, 46f, 8f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 12.3f);
        b.SimpleAoe(34744u, HazardShape.Rect, 46f, 8f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 12.3f);
        // Arcane Revelation mirrors & spheres, Twofold Revelation
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33293u, severity: 2, hintCode: "arcane_mirrors_light");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33294u, severity: 2, hintCode: "arcane_mirrors_dark");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33295u, severity: 2, hintCode: "arcane_spheres_light");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33296u, severity: 2, hintCode: "arcane_spheres_dark");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33297u, severity: 2, hintCode: "twofold_light");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33298u, severity: 2, hintCode: "twofold_dark");
        b.SimpleAoe(33299u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 5.5f);
        b.SimpleAoe(33300u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 5.5f);
        b.SimpleAoe(33301u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 5.5f);
        b.SimpleAoe(33302u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 5.5f);
        // Lightstream rotating beam cues (CW=156, CCW=157)
        b.Icon(156u, 1156, 50f, 8f);
        b.Icon(157u, 1157, 50f, 8f);
        // Dark Current rotating circles (range 8 circle)
        b.SimpleAoe(33289u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 7f);
        b.SimpleAoe(33290u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 1.1f);
        // Tower failure raidwide
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33320u, severity: 5, hintCode: "massive_explosion");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 33322u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33303u, 6f, repeatActionId: 33304u, repeatCount: 5, defaultDurationSec: 5f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33276u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33277u, 3f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33266u, 6f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 33267u, 13f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33312u, 6f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 33313u, 13f));
        ActivatePersistentComponent(new KnockbackComponent(this, 34694u, 11f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 34695u, 11f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new RotatingAoeComponent(this, 33287u, 33288u, HazardShape.Rect, 50f, 5f, -0.1745f, 1.1f, maxRotations: 7));
        ActivatePersistentComponent(new TowerComponent(this, 33319u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new TetherComponent(this, 236u, TetherMechanicKind.StretchTether, distanceYalms: 20f));
        ActivatePersistentComponent(new TetherComponent(this, 237u, TetherMechanicKind.StretchTether, distanceYalms: 20f));
        ActivatePersistentComponent(new TetherComponent(this, 238u, TetherMechanicKind.StretchTether, distanceYalms: 20f));
        ActivatePersistentComponent(new TetherComponent(this, 239u, TetherMechanicKind.StretchTether, distanceYalms: 20f));
        ActivatePersistentComponent(new TetherComponent(this, 240u, TetherMechanicKind.Chains, distanceYalms: 7f));
        ActivatePersistentComponent(new TetherComponent(this, 241u, TetherMechanicKind.Chains, distanceYalms: 7f));
    }
}
