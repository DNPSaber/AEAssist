using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.C02amrSavage;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 947 for duty 'c02amr_savage' (Territory 1156).
/// </summary>
public sealed class C02amrSavageEncounterScript : MultiBossEncounterScript
{
    public const string Key = "c02amr_savage";
    public const uint MapTerritoryId = 1156u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public C02amrSavageEncounterScript()
    {
        RegisterBoss(new C020STrash1Module(), [0x3FA2u]);
        RegisterBoss(new C021SShishioModule(), [0x3F4Du]);
        RegisterBoss(new C020STrash2Module(), [0x3F9Fu]);
        RegisterBoss(new C022SGoraiModule(), [0x3F63u]);
        RegisterBoss(new C023SMokoModule(), [0x3F8Eu]);
    }

    private sealed class C020STrash1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C020STrash1Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 19.5f, 19.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C02AMR/C020Trash/C020Trash1.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 19.5f, 19.5f));
            b.Oid(0x3FA2u, 10, isBoss: true);
        }
    }

    private sealed class C021SShishioModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C021SShishioModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, -100f), 24.5f, 24.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C02AMR/C021Shishio/C021Shishio.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, -100f), 24.5f, 24.5f));
            b.Oid(0x3F4Du, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 33857u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 33861u, statusId: 0u, severity: 5, hintCode: "enrage");
            b.SimpleAoe(33859u, HazardShape.Cone, 25f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33849u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33829u, HazardShape.Rect, 60f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33830u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33831u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33832u, HazardShape.Circle, 23f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33834u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33835u, HazardShape.Rect, 100f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33836u, HazardShape.Rect, 100f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33837u, HazardShape.Rect, 100f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33838u, HazardShape.Rect, 60f, 6f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(33839u, HazardShape.Rect, 60f, 6f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(33840u, HazardShape.Rect, 10f, 50f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33842u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33843u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33844u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 7f, actionId: 33858u, isTankBuster: true));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [33850u, 33851u], [0f, 8f], [15f, 30f], intervalSec: 4.0f));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [33852u, 33853u], [8f, 0f], [30f, 15f], intervalSec: 4.0f));
            ActivatePersistentComponent(new TowerComponent(this, 33846u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 33847u, 15f));
        }
    }

    private sealed class C020STrash2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C020STrash2Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(300f, 0f), 19.5f, 39.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C02AMR/C020Trash/C020Trash2.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(300f, 0f), 19.5f, 39.5f));
            b.Oid(0x3F9Fu, 10, isBoss: true);
        }
    }

    private sealed class C022SGoraiModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C022SGoraiModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(300f, -120f), 22.5f, 22.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C02AMR/C022Gorai/C022Gorai.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(300f, -120f), 22.5f, 22.5f));
            b.Oid(0x3F63u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34133u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34102u, statusId: 0u, severity: 5, hintCode: "enrage");
            b.SimpleAoe(34108u, HazardShape.Rect, 46f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34109u, HazardShape.Rect, 46f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34113u, HazardShape.Rect, 46f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34111u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34112u, HazardShape.Donut, 16f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34131u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34123u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34121u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34122u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34124u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34110u, HazardShape.Cross, 60f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 34132u, iconId: 344u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new TowerComponent(this, 34116u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new TowerComponent(this, 34118u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new ExaflareComponent(this, 34125u, 34126u, radiusYalms: 6f, stepDistanceYalms: 6f, intervalSec: 1.5f, totalExplosions: 5));
            ActivatePersistentComponent(new KnockbackComponent(this, 34127u, 16f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class C023SMokoModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C023SMokoModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-200f, 0f), 24.5f, 24.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C02AMR/C023Moko/C023Moko.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-200f, 0f), 24.5f, 24.5f));
            b.Oid(0x3F8Eu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34316u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34314u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34273u, statusId: 0u, severity: 5, hintCode: "enrage");
            b.SimpleAoe(34276u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34277u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34278u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34279u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34286u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34287u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34288u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34289u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34304u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34305u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34306u, HazardShape.Rect, 60f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34294u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34295u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34296u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34308u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34309u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34310u, HazardShape.Rect, 60f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34302u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34729u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34303u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34730u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 40f, 0.785f, actionId: 34317u, isTankBuster: true));
        }
    }
}
