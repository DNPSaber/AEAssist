using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.C02amr;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 946 for duty 'c02amr' (Territory 1155).
/// </summary>
public sealed class C02amrEncounterScript : MultiBossEncounterScript
{
    public const string Key = "c02amr";
    public const uint MapTerritoryId = 1155u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public C02amrEncounterScript()
    {
        RegisterBoss(new C020NTrash1Module(), [0x3FA0u]);
        RegisterBoss(new C021NShishioModule(), [0x3F48u]);
        RegisterBoss(new C020NTrash2Module(), [0x3F99u]);
        RegisterBoss(new C022NGoraiModule(), [0x3F61u]);
        RegisterBoss(new C023NMokoModule(), [0x3F89u]);
    }

    private sealed class C020NTrash1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C020NTrash1Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 19.5f, 19.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C02AMR/C020Trash/C020Trash1.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 19.5f, 19.5f));
            b.Oid(0x3FA0u, 10, isBoss: true);
        }
    }

    private sealed class C021NShishioModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C021NShishioModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, -100f), 24.5f, 24.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C02AMR/C021Shishio/C021Shishio.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, -100f), 24.5f, 24.5f));
            b.Oid(0x3F48u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 33818u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 33822u, statusId: 0u, severity: 5, hintCode: "enrage");
            b.SimpleAoe(33820u, HazardShape.Cone, 25f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33810u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33790u, HazardShape.Rect, 60f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33791u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33792u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33793u, HazardShape.Circle, 23f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33795u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33796u, HazardShape.Rect, 100f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33797u, HazardShape.Rect, 100f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33798u, HazardShape.Rect, 100f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33799u, HazardShape.Rect, 60f, 6f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(33800u, HazardShape.Rect, 60f, 6f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(33801u, HazardShape.Rect, 10f, 50f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33803u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33804u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33805u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 7f, actionId: 33819u, isTankBuster: true));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [33811u, 33812u], [0f, 8f], [15f, 30f], intervalSec: 4.0f));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [33813u, 33814u], [8f, 0f], [30f, 15f], intervalSec: 4.0f));
            ActivatePersistentComponent(new TowerComponent(this, 33807u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 33808u, 15f));
        }
    }

    private sealed class C020NTrash2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C020NTrash2Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(300f, 0f), 19.5f, 39.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C02AMR/C020Trash/C020Trash2.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(300f, 0f), 19.5f, 39.5f));
            b.Oid(0x3F99u, 10, isBoss: true);
        }
    }

    private sealed class C022NGoraiModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C022NGoraiModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(300f, -120f), 22.5f, 22.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C02AMR/C022Gorai/C022Gorai.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(300f, -120f), 22.5f, 22.5f));
            b.Oid(0x3F61u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34101u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34102u, statusId: 0u, severity: 5, hintCode: "enrage");
            b.SimpleAoe(34059u, HazardShape.Rect, 46f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34060u, HazardShape.Rect, 46f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34065u, HazardShape.Rect, 46f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34062u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34063u, HazardShape.Donut, 16f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34097u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34085u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34082u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34083u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34087u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34061u, HazardShape.Cross, 60f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 34099u, iconId: 344u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new TowerComponent(this, 34073u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new TowerComponent(this, 34075u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new ExaflareComponent(this, 34089u, 34090u, radiusYalms: 6f, stepDistanceYalms: 6f, intervalSec: 1.5f, totalExplosions: 5));
            ActivatePersistentComponent(new KnockbackComponent(this, 34092u, 16f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class C023NMokoModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C023NMokoModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-200f, 0f), 24.5f, 24.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C02AMR/C023Moko/C023Moko.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-200f, 0f), 24.5f, 24.5f));
            b.Oid(0x3F89u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34272u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34270u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34273u, statusId: 0u, severity: 5, hintCode: "enrage");
            b.SimpleAoe(34224u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34225u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34226u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34227u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34234u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34235u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34236u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34237u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34257u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34258u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34259u, HazardShape.Rect, 60f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34244u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34245u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34246u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34261u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34262u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34263u, HazardShape.Rect, 60f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34255u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34727u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34256u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34728u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 40f, 0.785f, actionId: 34275u, isTankBuster: true));
        }
    }
}
