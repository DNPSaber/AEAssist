using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P4s1;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 801 for duty 'p4s1' (Territory 1009).
/// </summary>
public sealed class P4s1EncounterScript : MultiBossEncounterScript
{
    public const string Key = "p4s1";
    public const uint MapTerritoryId = 1009u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P4s1EncounterScript()
    {
        RegisterBoss(new P4S1Module(), [0x35FDu]);
        RegisterBoss(new P4S2Module(), [0x3600u]);
    }

    private sealed class P4S1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public P4S1Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Savage/P4S1Hesperos/P4S1.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
            b.Oid(0x35FDu, 10, isBoss: true);

            // Elegant Evisceration dual-hit tankbuster
            b.CombatHint(CombatHintKind.TankBuster, actionId: 26649u, severity: 5, hintCode: "elegant_evisceration_second");
            // Pinax corner elemental squares (10 forward, 10 back, halfWidth 10)
            b.SimpleAoe(27092u, HazardShape.Rect, 10f, 10f, 10f, AoeOriginSource.SourceActor, defaultDurationSec: 5f);
            b.SimpleAoe(27093u, HazardShape.Rect, 10f, 10f, 10f, AoeOriginSource.SourceActor, defaultDurationSec: 5f);
            b.SimpleAoe(27094u, HazardShape.Rect, 10f, 10f, 10f, AoeOriginSource.SourceActor, defaultDurationSec: 5f);
            b.SimpleAoe(27095u, HazardShape.Rect, 10f, 10f, 10f, AoeOriginSource.SourceActor, defaultDurationSec: 5f);
            // Periaktoi danger corner squares (10 forward, 10 back, halfWidth 10)
            b.SimpleAoe(27129u, HazardShape.Rect, 10f, 10f, 10f, AoeOriginSource.SourceActor, defaultDurationSec: 5f);
            b.SimpleAoe(27130u, HazardShape.Rect, 10f, 10f, 10f, AoeOriginSource.SourceActor, defaultDurationSec: 5f);
            b.SimpleAoe(27131u, HazardShape.Rect, 10f, 10f, 10f, AoeOriginSource.SourceActor, defaultDurationSec: 5f);
            b.SimpleAoe(27132u, HazardShape.Rect, 10f, 10f, 10f, AoeOriginSource.SourceActor, defaultDurationSec: 5f);
            // Belone Bursts orb resolution hits and Cursed Casting role-call checks
            b.CombatHint(CombatHintKind.Raidwide, actionId: 27098u, severity: 3, hintCode: "belone_bursts_tank");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 27099u, severity: 3, hintCode: "belone_bursts_healer");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 27100u, severity: 3, hintCode: "belone_bursts_dps");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 27112u, severity: 4, hintCode: "cursed_casting_2");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 27113u, severity: 4, hintCode: "cursed_casting_1");
            // Shifting Strike sword cone (range 50 120-deg -> halfAngle 60 deg = 1.047 rad)
            b.SimpleAoe(27142u, HazardShape.Cone, 50f, 1.047f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 3f);
            // Role Call / Acting / OrbRole / ThriceComeRuin status debuffs
            b.Status(2056u, 1056); // OrbRole
            b.Status(2530u, 1530); // ThriceComeRuin
            b.Status(2802u, 1802); // RoleCall
            b.Status(2803u, 1803); // Miscast
            b.Status(2925u, 1925); // ActingDPS
            b.Status(2926u, 1926); // ActingHealer
            b.Status(2927u, 1927); // ActingTank
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new TowerComponent(this, 27102u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new TowerComponent(this, 27103u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new KnockbackComponent(this, 27137u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new TetherComponent(this, 89u, TetherMechanicKind.InterceptTether, distanceYalms: 15f));
            ActivatePersistentComponent(new TetherComponent(this, 165u, TetherMechanicKind.StretchTether, distanceYalms: 15f));
        }
    }

    private sealed class P4S2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public P4S2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Savage/P4S2Hesperos/P4S2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
            b.Oid(0x3600u, 10, isBoss: true);

            // Wreath of Thorns explosion AoEs (radius 20) and knockback cue
            b.SimpleAoe(27149u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 3f);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 27152u, severity: 3, hintCode: "akanthai_knockback");
            // Hell's Sting cones (range 50 30-deg -> halfAngle 15 deg = 0.262 rad)
            b.SimpleAoe(27168u, HazardShape.Cone, 50f, 0.262f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
            b.SimpleAoe(27169u, HazardShape.Cone, 50f, 0.262f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
            // Kothornos Kick jump (radius 10) and Quake cones (range 50 90-deg -> halfAngle 45 deg = 0.785 rad)
            b.SimpleAoe(27171u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.TargetActor, defaultDurationSec: 2f);
            b.SimpleAoe(27172u, HazardShape.Cone, 50f, 0.785f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
            b.SimpleAoe(28276u, HazardShape.Cone, 50f, 0.785f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
            // Nearsight / Farsight cues and AoEs (radius 5)
            b.CombatHint(CombatHintKind.TankBuster, actionId: 27174u, severity: 4, hintCode: "nearsight");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 27175u, severity: 4, hintCode: "farsight");
            b.SimpleAoe(27176u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.TargetActor, defaultDurationSec: 2f);
            b.SimpleAoe(28123u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.TargetActor, defaultDurationSec: 2f);
            // Dark Design cue and Heart Stake second hit tankbuster
            b.CombatHint(CombatHintKind.Raidwide, actionId: 27177u, severity: 2, hintCode: "dark_design");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 28279u, severity: 5, hintCode: "heart_stake_second");
            // Wreath of Thorns headmarkers (Dark=301, Fire=303)
            b.Icon(301u, 2301, 20f, 8f);
            b.Icon(303u, 2303, 6f, 8f, isStack: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 28280u, iconId: 0u));
            ActivatePersistentComponent(new TowerComponent(this, 27150u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 27164u, 5f));
            ActivatePersistentComponent(new TetherComponent(this, 173u, TetherMechanicKind.Chains, distanceYalms: 20f));
        }
    }
}
