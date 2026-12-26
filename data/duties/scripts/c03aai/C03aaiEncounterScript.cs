using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.C03aai;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 979 for duty 'c03aai' (Territory 1179).
/// </summary>
public sealed class C03aaiEncounterScript : MultiBossEncounterScript
{
    public const string Key = "c03aai";
    public const uint MapTerritoryId = 1179u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public C03aaiEncounterScript()
    {
        RegisterBoss(new C030NKiwakinModule(), [0x40C8u]);
        RegisterBoss(new C030NSnipperModule(), [0x40C9u]);
        RegisterBoss(new C030NRayModule(), [0x40CCu]);
        RegisterBoss(new C030NMonkModule(), [0x40CBu]);
        RegisterBoss(new C031NKetudukeModule(), [0x409Cu]);
        RegisterBoss(new C030NWoodGolemModule(), [0x40D0u]);
        RegisterBoss(new C030NIslekeeperModule(), [0x40D1u]);
        RegisterBoss(new C032NLalaModule(), [0x403Eu]);
        RegisterBoss(new C033NStaticeModule(), [0x405Du]);
    }

    private sealed class C030NKiwakinModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030NKiwakinModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030Kiwakin.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f));
            b.Oid(0x40C8u, 10, isBoss: true);
        }
    }

    private sealed class C030NSnipperModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030NSnipperModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030Snipper.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f));
            b.Oid(0x40C9u, 10, isBoss: true);
        }
    }

    private sealed class C030NRayModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030NRayModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030Ray.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f));
            b.Oid(0x40CCu, 10, isBoss: true);
        }
    }

    private sealed class C030NMonkModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030NMonkModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030Monk.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f));
            b.Oid(0x40CBu, 10, isBoss: true);
        }
    }

    private sealed class C031NKetudukeModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C031NKetudukeModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C031Ketuduke/C031Ketuduke.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f));
            b.Oid(0x409Cu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 35541u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 35502u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 35526u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.SimpleAoe(35500u, HazardShape.Rect, 76f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35499u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35537u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35516u, HazardShape.Rect, 20f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35529u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35531u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [35532u, 35535u], [0f, 8f], [14f, 60f], intervalSec: 1.0f));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [35534u, 35533u], [8f, 0f], [60f, 14f], intervalSec: 1.0f));
            ActivatePersistentComponent(new KnockbackComponent(this, 35521u, 12f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 35504u, 20f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new TowerComponent(this, 35522u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        }
    }

    private sealed class C030NWoodGolemModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030NWoodGolemModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(200f, 128f), 30f, 30f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030WoodGolem.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(200f, 128f), 30f, 30f));
            b.Oid(0x40D0u, 10, isBoss: true);
        }
    }

    private sealed class C030NIslekeeperModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030NIslekeeperModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(200f, 128f), 30f, 30f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030Islekeeper.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(200f, 128f), 30f, 30f));
            b.Oid(0x40D1u, 10, isBoss: true);
        }
    }

    private sealed class C032NLalaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C032NLalaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(200f, 0f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C032Lala/C032Lala.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(200f, 0f), 20f, 20f));
            b.Oid(0x403Eu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 34989u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34990u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.SimpleAoe(34959u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34961u, HazardShape.Rect, 8f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34970u, HazardShape.Rect, 8f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34963u, HazardShape.Cross, 50f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34980u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34985u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 34984u, 8f));
        }
    }

    private sealed class C033NStaticeModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C033NStaticeModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-200f, 0f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C033Statice/C033Statice.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-200f, 0f), 20f));
            b.Oid(0x405Du, 10, isBoss: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 35144u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 35145u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 35875u, statusId: 0u, severity: 5, hintCode: "enrage");
            b.SimpleAoe(35148u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35165u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35151u, HazardShape.Rect, 40f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35158u, HazardShape.Donut, 12f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 35150u, 13f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new ForcedMarchComponent(this, 3538u, backwardStatusId: 3539u, leftStatusId: 3540u, rightStatusId: 3541u, marchDistanceYalms: 2f));
            ActivatePersistentComponent(new RotatingAoeComponent(this, 35154u, 35321u, HazardShape.Rect, 12f, 2.5f, 0.175f, 1.0f, 12));
            ActivatePersistentComponent(new TetherComponent(this, 9u, TetherMechanicKind.Chains, distanceYalms: 20f));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 97u, 20f, durationSec: 5f, clearActionId: 35168u));
            ActivatePersistentComponent(new StackWithIconComponent(this, 347u, 35167u, 3f, durationSec: 5f));
        }
    }
}
