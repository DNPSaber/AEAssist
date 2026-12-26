using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P9skokytos;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 937 for duty 'p9skokytos' (Territory 1148).
/// </summary>
public sealed class P9skokytosEncounterScript : EcsEncounterModule
{
    public const string Key = "p9skokytos";
    public const uint MapTerritoryId = 1148u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P9skokytosEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Savage/P9SKokytos/P9SKokytos.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x3ED7u, 10, isBoss: true);
        b.SimpleAoe(33118u, HazardShape.Rect, 4f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33119u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33121u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34709u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34710u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33139u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33140u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Raidwides and visual cues
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33101u, severity: 4, hintCode: "gluttonys_augur");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33051u, severity: 4, hintCode: "soul_surge");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33159u, severity: 4, hintCode: "beastly_fury");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33160u, severity: 5, hintCode: "ecliptic_meteor");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33154u, severity: 5, hintCode: "shock_tower_fail");
        // Dualspell / Two Minds cues and Blizzard donuts (14-40 out, 8-40 in)
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33108u, severity: 2, hintCode: "dualspell_ice_fire");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33109u, severity: 2, hintCode: "dualspell_ice_lightning");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33058u, severity: 2, hintCode: "dualspell_visual_fire");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33059u, severity: 2, hintCode: "dualspell_visual_ice");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33116u, severity: 2, hintCode: "dualspell_visual_lightning");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33156u, severity: 2, hintCode: "two_minds_ice_fire");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33157u, severity: 2, hintCode: "two_minds_ice_lightning");
        b.SimpleAoe(33111u, HazardShape.Donut, 40f, 14f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 3f);
        b.SimpleAoe(33113u, HazardShape.Donut, 40f, 8f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 3f);
        // Front/Rear Combination cues and Roundhouse/Swinging Kick AoEs
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33127u, severity: 2, hintCode: "front_combo_out");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33128u, severity: 2, hintCode: "front_combo_in");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33129u, severity: 2, hintCode: "rear_combo_out");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33130u, severity: 2, hintCode: "rear_combo_in");
        b.SimpleAoe(33336u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 0.7f);
        b.SimpleAoe(33337u, HazardShape.Donut, 20f, 8f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 0.7f);
        b.SimpleAoe(33314u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 0.7f);
        b.SimpleAoe(33315u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 0.7f);
        // Archaic Demolish and Chimeric Succession / Firestrikes cues
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33133u, severity: 3, hintCode: "archaic_demolish");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 34702u, severity: 2, hintCode: "front_firestrikes");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 34703u, severity: 2, hintCode: "rear_firestrikes");
        // Levinstrike Summoning explosions and defamations (Icemeld range 20)
        b.SimpleAoe(33151u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 2f);
        b.SimpleAoe(33155u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 3f);
        b.SimpleAoe(33168u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 3f);
        b.SimpleAoe(33169u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 3f);
        b.SimpleAoe(33170u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 3f);
        // Thunderbolt proteans (range 40 45-deg cone -> halfAngle 0.393 rad)
        b.SimpleAoe(33146u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
        // Levinstrike limit cut icons (1-8) and Ecliptic Meteor comet marker
        b.Icon(79u, 1079, 6f, 10f);
        b.Icon(80u, 1080, 6f, 10f);
        b.Icon(81u, 1081, 6f, 10f);
        b.Icon(82u, 1082, 6f, 10f);
        b.Icon(83u, 1083, 6f, 10f);
        b.Icon(84u, 1084, 6f, 10f);
        b.Icon(85u, 1085, 6f, 10f);
        b.Icon(86u, 1086, 6f, 10f);
        b.Icon(435u, 1435, 10f, 7f);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2013313u, dropActionId: 33137u));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3EDAu], priority: 10));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 468u, 6f, durationSec: 5f, clearActionId: 33106u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 330u, 20f, durationSec: 6f, clearActionId: 33152u));
        ActivatePersistentComponent(new KnockbackComponent(this, 33120u, 21f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33122u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33134u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33144u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 34707u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 34708u, 6f));
        ActivatePersistentComponent(new TowerComponent(this, 33153u, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
    }
}
