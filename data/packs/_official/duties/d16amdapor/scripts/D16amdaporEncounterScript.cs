using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D16amdapor;

/// <summary>
/// Encounter script for Amdapor Keep (d16amdapor, Territory 167, CFC 14).
/// Verified against CN Lumina (584, 1045..1048, 1072..1089), planmap.lgb LVD_maprange_01/02,
/// and BMR CFC 14. Strictly isolated from hard mode d31amdaporkeephard (T189 / C29).
/// </summary>
public sealed class D16amdaporEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d16amdapor";
    public const uint MapTerritoryId = 167u;

    public const uint OidPsycheflayer = 0x5D1u;
    public const uint OidDemonWall = 0x283u;
    public const uint OidAnantaboga = 0x5CCu;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D16amdaporEncounterScript()
    {
        RegisterBoss(new D161PsycheflayerModule(), [OidPsycheflayer]);
        RegisterBoss(new D162DemonWallModule(), [OidDemonWall]);
        RegisterBoss(new D163AnantabogaModule(), [OidAnantaboga]);
    }

    private sealed class D161PsycheflayerModule : EcsEncounterModule
    {
        // Verified inside planmap.lgb MR 5681124 ((-16, 0), hw=64, hl=40).
        private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Circle(new Vector2(-29f, 0f), 40f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D161PsycheflayerModule()
            : base(BaseBounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D16Amdapor/D161Psycheflayer.cs
            b.BaseArena(BaseBounds);
            b.Oid(OidPsycheflayer, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1088u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 1079u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1078u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 1085u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina: 1087u cast=7.0s (fixes 3.0s truncation), 1086u cast=2.5s, 1084u cast=3.0s ta=true.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1087u, HazardShape.Circle, 30.5f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1086u, HazardShape.Rect, 12.76f, 4f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1084u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            // Scoped 1083u Void Fire II to OidPsycheflayer so adds cannot emit fake 5y circles on targets.
            ActivatePersistentComponent(new CleaveComponent(this, 1083u, HazardShape.Circle, 5f, 0f, activeOnlyDuringCast: false, enemyOids: [OidPsycheflayer], originAtTarget: true));
        }
    }

    private sealed class D162DemonWallModule : EcsEncounterModule
    {
        // Verified inside planmap.lgb MR 4323387 ((200, -110), hw=30, hl=85); bg.lgb guardrail pillars sit at X=192/208 -> safe corridor half-width 7.5y.
        private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Rect(new Vector2(200f, -131f), 7.5f, 21f, 0f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D162DemonWallModule()
            : base(BaseBounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D16Amdapor/D162DemonWall.cs
            b.BaseArena(BaseBounds);
            b.Oid(OidDemonWall, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina: 1046u cast=2.0s (fixes 2x over-duration), 1045u cast=3.0s, both CT=4 ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1046u, HazardShape.Rect, 50f, 3.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1045u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new KnockbackComponent(this, 1047u, 20f, isRadial: true, ignoreImmunity: true, isDrawIn: false));
        }
    }

    private sealed class D163AnantabogaModule : EcsEncounterModule
    {
        // Verified inside planmap.lgb MR 4323431 ((20, 0), hw=40, hl=40).
        private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Rect(new Vector2(10f, 0f), 25f, 25f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D163AnantabogaModule()
            : base(BaseBounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D16Amdapor/D163Anantaboga.cs
            b.BaseArena(BaseBounds);
            b.Oid(OidAnantaboga, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina: 1077u cast=3.5s ta=true; 1073u cast=2.5s SA; 584u cast=1.0s SA (fixes 4x over-duration).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1077u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1073u, HazardShape.Cone, 35.5f, 0.785f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 584u, HazardShape.Cone, 11.5f, 0.785f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 1.0f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 11.5f, entityDataId: 1486u, dropActionId: 0u));
            // Own 1074u (Imminent Catastrophe) as a raidwide hint instead of emitting a zero-blocker 100y LoS killzone
            // until static statue segmentBlockers are verified from sqpack/LGB.
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 1074u, StatusId = 0u, Severity = 4, HintCode = "imminent_catastrophe" },
            ]));
            // Scoped 1072u cleave to OidAnantaboga so adds cannot emit fake 11.5y cones.
            ActivatePersistentComponent(new CleaveComponent(this, 1072u, HazardShape.Cone, 11.5f, 0.785f, activeOnlyDuringCast: false, enemyOids: [OidAnantaboga], originAtTarget: false));
        }
    }
}
