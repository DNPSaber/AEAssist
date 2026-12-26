using System.Numerics;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Criticalengagement1346;

public sealed partial class Criticalengagement1346EncounterScript
{
    private sealed class FTME1TwoHeadedAevisModule : EncounterModule
    {
        public FTME1TwoHeadedAevisModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-900f, 700f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/ForkedTowerMagic/Extreme/FTME1TwoHeadedAevis/FTME1TwoHeadedAevis.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47641u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50728u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47630u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47639u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47640u, HazardShape.Donut, 60f, 18f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47629u, HazardShape.Donut, 60f, 18f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50727u, HazardShape.Donut, 60f, 18f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47702u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47703u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47685u, HazardShape.Cross, 35f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47686u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50706u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50707u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50708u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47721u, HazardShape.Rect, 60f, 2.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47722u, HazardShape.Rect, 60f, 2.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50699u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50700u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50701u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50702u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 344u, 6f, durationSec: 5f, clearActionId: 47751u));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47739u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 47749u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" }
            ]));
        }
    }

    private sealed class FTME2SwordDancerModule : EncounterModule
    {
        public FTME2SwordDancerModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(600f, 704f), 24f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/ForkedTowerMagic/Extreme/FTME2SwordDancer/FTME2SwordDancer.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49621u, HazardShape.Rect, 24f, 3.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49622u, HazardShape.Rect, 48f, 3.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50527u, HazardShape.Rect, 11.5f, 3.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50528u, HazardShape.Rect, 21.5f, 3.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49674u, HazardShape.Rect, 30f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49635u, HazardShape.DonutSector, 14f, 9f, 0.785f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49637u, HazardShape.DonutSector, 24f, 19f, 0.785f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50064u, HazardShape.DonutSector, 24f, 19f, 0.785f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49636u, HazardShape.DonutSector, 19f, 14f, 0.785f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49639u, HazardShape.DonutSector, 19f, 14f, 0.785f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50063u, HazardShape.DonutSector, 19f, 14f, 0.785f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49645u, HazardShape.Rect, 48f, 48f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49655u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49648u, HazardShape.Donut, 60f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49649u, HazardShape.Donut, 60f, 15f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49650u, HazardShape.Donut, 60f, 20f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49651u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49652u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49653u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49672u, HazardShape.Rect, 60f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49661u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new Knockback(this, 49660u, 26f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 49675u, StatusId = 0u, Severity = 3, HintCode = "raidwide" }
            ]));
        }
    }

    private sealed class FTME3NecrophobiaModule : EncounterModule
    {
        public FTME3NecrophobiaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 800f), 24f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/ForkedTowerMagic/Extreme/FTME3Necrophobia/FTME3Necrophobia.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47490u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47494u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47521u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47510u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47491u, HazardShape.Cross, 45f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47495u, HazardShape.Cross, 45f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47522u, HazardShape.Cross, 45f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47511u, HazardShape.Cross, 45f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47493u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47497u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50358u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47513u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47504u, HazardShape.Rect, 30f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47502u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47500u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47501u, HazardShape.Rect, 10f, 30f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47509u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47482u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 47505u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" }
            ]));
        }
    }

    private sealed class FTME4IndexModule : EncounterModule
    {
        private static readonly Vector2 Center = new(0f, -628f);

        private static ArenaBoundsSpec BuildInitialArena()
        {
            Span<ArenaCutout> holes =
            [
                ArenaCutout.Circle(Center, 5.2f),
                ArenaCutout.Circle(new Vector2(-21.2f, -628f), 1.8f),
                ArenaCutout.Circle(new Vector2(21.2f, -628f), 1.8f),
                ArenaCutout.Circle(new Vector2(0f, -649.2f), 1.8f),
                ArenaCutout.Circle(new Vector2(0f, -606.8f), 1.8f)
            ];
            return ArenaBoundsSpec.Circle(Center, 28f).WithCutouts(holes);
        }

        public FTME4IndexModule()
            : base(BuildInitialArena())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/ForkedTowerMagic/Extreme/FTME4Index/FTME4Index.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48913u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48423u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48912u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48422u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48915u, HazardShape.Cone, 30f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48914u, HazardShape.Cone, 30f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48452u, HazardShape.Donut, 15f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48451u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48445u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48450u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48455u, HazardShape.Rect, 15f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48916u, HazardShape.Rect, 15f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 344u, 6f, durationSec: 5.1f, clearActionId: 48458u));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 466u, 6f, durationSec: 5.1f, clearActionId: 48459u));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 48415u, StatusId = 0u, Severity = 3, HintCode = "raidwide" }
            ]));
        }
    }
}
