using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.C03aaiSavage;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 980 for duty 'c03aai_savage' (Territory 1180).
/// </summary>
public sealed class C03aaiSavageEncounterScript : MultiBossEncounterScript
{
    public const string Key = "c03aai_savage";
    public const uint MapTerritoryId = 1180u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public C03aaiSavageEncounterScript()
    {
        RegisterBoss(new C030SKiwakinModule(), [0x40D2u]);
        RegisterBoss(new C030SSnipperModule(), [0x40D3u]);
        RegisterBoss(new C030SRayModule(), [0x40D6u]);
        RegisterBoss(new C030SMonkModule(), [0x40D5u]);
        RegisterBoss(new C031SKetudukeModule(), [0x40A3u]);
        RegisterBoss(new C030SWoodGolemModule(), [0x40DAu]);
        RegisterBoss(new C030SIslekeeperModule(), [0x40DBu]);
        RegisterBoss(new C032SLalaModule(), [0x40DCu]);
        RegisterBoss(new C033SStaticeModule(), [0x4065u]);
    }

    private sealed class C030SKiwakinModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030SKiwakinModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030Kiwakin.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f));
            b.Oid(0x40D2u, 10, isBoss: true);
        }
    }

    private sealed class C030SSnipperModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030SSnipperModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030Snipper.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f));
            b.Oid(0x40D3u, 10, isBoss: true);
        }
    }

    private sealed class C030SRayModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030SRayModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030Ray.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f));
            b.Oid(0x40D6u, 10, isBoss: true);
        }
    }

    private sealed class C030SMonkModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030SMonkModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030Monk.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f));
            b.Oid(0x40D5u, 10, isBoss: true);
        }
    }

    private sealed class C031SKetudukeModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C031SKetudukeModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C031Ketuduke/C031Ketuduke.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f));
            b.Oid(0x40A3u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 35565u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 35549u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 35556u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.SimpleAoe(35548u, HazardShape.Rect, 76f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35547u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35563u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35552u, HazardShape.Rect, 20f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35557u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35558u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [35559u, 35562u], [0f, 8f], [14f, 60f], intervalSec: 1.0f));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [35561u, 35560u], [8f, 0f], [60f, 14f], intervalSec: 1.0f));
            ActivatePersistentComponent(new KnockbackComponent(this, 35553u, 12f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 35504u, 20f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new TowerComponent(this, 35554u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        }
    }

    private sealed class C030SWoodGolemModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030SWoodGolemModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(200f, 128f), 30f, 30f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030WoodGolem.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(200f, 128f), 30f, 30f));
            b.Oid(0x40DAu, 10, isBoss: true);
        }
    }

    private sealed class C030SIslekeeperModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030SIslekeeperModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(200f, 128f), 30f, 30f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030Islekeeper.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(200f, 128f), 30f, 30f));
            b.Oid(0x40DBu, 10, isBoss: true);
        }
    }

    private sealed class C032SLalaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C032SLalaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(200f, 0f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C032Lala/C032Lala.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(200f, 0f), 20f, 20f));
            b.Oid(0x40DCu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 35844u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 35845u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.SimpleAoe(35814u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35816u, HazardShape.Rect, 8f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35825u, HazardShape.Rect, 8f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35818u, HazardShape.Cross, 50f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35835u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35840u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 35839u, 8f));
        }
    }

    private sealed class C033SStaticeModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C033SStaticeModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-200f, 0f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C033Statice/C033Statice.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-200f, 0f), 20f));
            b.Oid(0x4065u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 35173u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 35174u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 35875u, statusId: 0u, severity: 5, hintCode: "enrage");
            b.SimpleAoe(35177u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35194u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35180u, HazardShape.Rect, 40f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35187u, HazardShape.Donut, 12f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 35179u, 13f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new ForcedMarchComponent(this, 3538u, backwardStatusId: 3539u, leftStatusId: 3540u, rightStatusId: 3541u, marchDistanceYalms: 2f));
            ActivatePersistentComponent(new RotatingAoeComponent(this, 35183u, 35323u, HazardShape.Rect, 12f, 2.5f, 0.175f, 1.0f, 12));
            ActivatePersistentComponent(new TetherComponent(this, 9u, TetherMechanicKind.Chains, distanceYalms: 20f));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 97u, 20f, durationSec: 5f, clearActionId: 35197u));
            ActivatePersistentComponent(new StackWithIconComponent(this, 347u, 35196u, 3f, durationSec: 5f));
        }
    }
}
