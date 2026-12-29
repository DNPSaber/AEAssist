using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Astheheavensburn;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 804 for duty 'astheheavensburn' (Territory 1012).
/// </summary>
public sealed class AstheheavensburnEncounterScript : MultiBossEncounterScript
{
    public const string Key = "astheheavensburn";
    public const uint MapTerritoryId = 1012u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public AstheheavensburnEncounterScript()
    {
        RegisterBoss(new TerminusIdolizerModule(), [0x35E9u]);
        RegisterBoss(new TerminusLaceratorModule(), [0x35ECu]);
        RegisterBoss(new TerminusVanquisherModule(), [0x35EEu]);
    }

    private sealed class TerminusIdolizerModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public TerminusIdolizerModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-300.75f, 151.46f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Quest/MSQ/AsTheHeavensBurn/P1TerminusIdolizer.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-300.75f, 151.46f), 19.5f));
            b.Oid(0x35E9u, 10, isBoss: true);
            b.SimpleAoe(27001u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(27006u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(27004u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(27003u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(26995u, HazardShape.Rect, 20f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 27007u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 26997u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 26996u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new Gaze(this, 26999u, invertLookAt: false));
        }
    }

    private sealed class TerminusLaceratorModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public TerminusLaceratorModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-260.28f, 80.73f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Quest/MSQ/AsTheHeavensBurn/P2TerminusLacerator.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-260.28f, 80.73f), 19.5f));
            b.Oid(0x35ECu, 10, isBoss: true);
            b.SimpleAoe(27026u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(27024u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(27025u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 27012u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 27014u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 6));
            ActivatePersistentComponent(new TowerComponent(this, 27021u, defaultRadiusYalms: 5f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new CleaveComponent(this, 27010u, HazardShape.Cone, 25f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x35ECu], originAtTarget: false));
        }
    }

    private sealed class TerminusVanquisherModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public TerminusVanquisherModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-260.28f, 80.73f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Quest/MSQ/AsTheHeavensBurn/P3TerminusVanquisher.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-260.28f, 80.73f), 19.5f));
            b.Oid(0x35EEu, 10, isBoss: true);
            b.SimpleAoe(27029u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(27040u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(27041u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(26239u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 27012u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 27014u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 6));
            ActivatePersistentComponent(new CleaveComponent(this, 27010u, HazardShape.Cone, 25f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x35EEu], originAtTarget: false));
            ActivatePersistentComponent(new StackWithCastComponent(this, 27036u, 7f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 27035u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 6));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 27038u, 6f));
            ActivatePersistentComponent(new KnockbackComponent(this, 27030u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
            ActivatePersistentComponent(new CleaveComponent(this, 27031u, HazardShape.Cone, 10f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x35EFu], originAtTarget: false));
        }
    }
}
