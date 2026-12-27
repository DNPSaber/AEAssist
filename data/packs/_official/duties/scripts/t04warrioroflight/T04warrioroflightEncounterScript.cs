using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T04warrioroflight;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 738 for duty 't04warrioroflight' (Territory 922).
/// </summary>
public sealed class T04warrioroflightEncounterScript : MultiBossEncounterScript
{
    public const string Key = "t04warrioroflight";
    public const uint MapTerritoryId = 922u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T04warrioroflightEncounterScript()
    {
        RegisterBoss(new T04WarriorOfLightP1Module(), [0x2DDDu]);
        RegisterBoss(new T04WarriorOfLightP2Module(), [0x2DDEu]);
    }

    private sealed class T04WarriorOfLightP1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public T04WarriorOfLightP1Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Trial/T04WarriorOfLight/T04WarriorOfLightP1.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
            b.Oid(0x2DDDu, 10, isBoss: true);
            b.SimpleAoe(20260u, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20290u, HazardShape.Cone, 50f, 0.463f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20300u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20299u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20261u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21076u, HazardShape.Cone, 60f, 0.803f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20240u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20241u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.StayMoveStatus(960u, StatusFactPolarity.Pyretic);
            b.SimpleAoe(20266u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 20296u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 21297u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 21628u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 20265u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 20263u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 20f, 0f, actionId: 20256u, iconId: 87u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.785f, actionId: 20260u, iconId: 0u, tetherId: 17u, isTankBuster: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20259u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 4));
            ActivatePersistentComponent(new StackWithCastComponent(this, 20253u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 20251u, 20f));
            ActivatePersistentComponent(new KnockbackComponent(this, 20252u, 30f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20254u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 4));
            ActivatePersistentComponent(new LineStackComponent(this, 0u, 20248u, lengthYalms: 50f, halfWidthYalms: 2.5f, durationSec: 6f, castActionId: 20294u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.803f, actionId: 21076u, iconId: 234u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 20264u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new StackWithIconComponent(this, 161u, 20237u, 6f, durationSec: 2f));
            ActivatePersistentComponent(new TowerComponent(this, 20258u, defaultRadiusYalms: 4f, defaultMinSoakers: 2, defaultMaxSoakers: 5));
        }
    }

    private sealed class T04WarriorOfLightP2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public T04WarriorOfLightP2Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Trial/T04WarriorOfLight/T04WarriorOfLightP2.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
            b.Oid(0x2DDEu, 10, isBoss: true);
            b.SimpleAoe(20260u, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20290u, HazardShape.Cone, 50f, 0.463f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20300u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20299u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20261u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21076u, HazardShape.Cone, 60f, 0.803f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20240u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(20241u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.StayMoveStatus(960u, StatusFactPolarity.Pyretic);
            b.SimpleAoe(20266u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 20296u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 21297u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 21628u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 20265u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 20263u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 20f, 0f, actionId: 20256u, iconId: 87u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.785f, actionId: 20260u, iconId: 0u, tetherId: 17u, isTankBuster: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20259u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 4));
            ActivatePersistentComponent(new StackWithCastComponent(this, 20253u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 20251u, 20f));
            ActivatePersistentComponent(new KnockbackComponent(this, 20252u, 30f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20254u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 4));
            ActivatePersistentComponent(new LineStackComponent(this, 0u, 20248u, lengthYalms: 50f, halfWidthYalms: 2.5f, durationSec: 6f, castActionId: 20294u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.803f, actionId: 21076u, iconId: 234u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 20264u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new StackWithIconComponent(this, 161u, 20237u, 6f, durationSec: 2f));
            ActivatePersistentComponent(new TowerComponent(this, 20258u, defaultRadiusYalms: 4f, defaultMinSoakers: 2, defaultMaxSoakers: 5));
        }
    }
}
