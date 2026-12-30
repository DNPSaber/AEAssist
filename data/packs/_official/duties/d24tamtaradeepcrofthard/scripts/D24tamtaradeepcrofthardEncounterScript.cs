using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D24tamtaradeepcrofthard;

/// <summary>
/// Encounter script for duty 'd24tamtaradeepcrofthard' (The Tam-Tara Deepcroft (Hard), Territory 373 / CFC 24).
/// Verified against CN Lumina (2389..2407) and T373 planmap.lgb; strictly isolated from d_f1d1_1037 (Territory 1037 / CFC 2).
/// </summary>
public sealed class D24tamtaradeepcrofthardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d24tamtaradeepcrofthard";
    public const uint MapTerritoryId = 373u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D24tamtaradeepcrofthardEncounterScript()
    {
        RegisterBoss(new D241LiavinneModule(), [0xBEAu]);
        RegisterBoss(new D242SpareBodyModule(), [0xBEDu]);
        RegisterBoss(new D243AvereBravearmModule(), [0xBF3u]);
    }

    private sealed class D241LiavinneModule : EcsEncounterModule
    {
        // planmap.lgb MR 4660182: c=(34.2, 24.1, 92.4) hw=21.7 hl=21.9 rot=0.69
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([
            new Vector2[] {
                new Vector2(30.4f, 117.9f), new Vector2(60.6f, 93.26f), new Vector2(36.02f, 63.06f), new Vector2(26.79f, 70.54f),
                new Vector2(27.51f, 71.43f), new Vector2(15.51f, 81.24f), new Vector2(14.78f, 80.35f), new Vector2(5.77f, 87.67f)
            }
        ]));

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D241LiavinneModule()
            : base(Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D24TamTaraDeepcroftHard/D241Liavinne.cs
            b.BaseArena(Bounds);
            b.Oid(0xBEAu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 2393u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Restrict 2389u cleave to Liavinne (0xBEAu) so zombie adds never emit an 8.5y frontal cone.
            ActivatePersistentComponent(new CleaveComponent(this, 2389u, HazardShape.Cone, 8.5f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0xBEAu], originAtTarget: false));
        }
    }

    private sealed class D242SpareBodyModule : EcsEncounterModule
    {
        // planmap.lgb MR 4660186: c=(88.1, 16.5, -44.4) hw=24.7 hl=21.8
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.Circle(new Vector2(88.1f, -41.2f), 19.5f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D242SpareBodyModule()
            : base(Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D24TamTaraDeepcroftHard/D242SpareBody.cs
            b.BaseArena(Bounds);
            b.Oid(0xBEDu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 2398u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // 2397u: Lumina CT=2, ER=6, cast=3.0s, Omen=1, targetArea=true (fixes default 4.0s).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 2397u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2004541u, dropActionId: 0u));
            // Restrict 2396u cleave to Spare Body (0xBEDu).
            ActivatePersistentComponent(new CleaveComponent(this, 2396u, HazardShape.Cone, 9.5f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0xBEDu], originAtTarget: false));
        }
    }

    private sealed class D243AvereBravearmModule : EcsEncounterModule
    {
        // planmap.lgb MR 4755390 cyl (-48.0, -14.3, r=23.7) & MR 4660198 (-52.1, -12.8, hw=21, hl=19)
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.Circle(new Vector2(-50.95f, -12.13f), 19.5f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D243AvereBravearmModule()
            : base(Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D24TamTaraDeepcroftHard/D243AvereBravearm.cs
            b.BaseArena(Bounds);
            b.Oid(0xBF3u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 2402u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // 2407u: Lumina CT=2, ER=6, cast=2.5s, Omen=1, targetArea=true (fixes default 4.0s).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 2407u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            // 2406u: Lumina CT=4, ER=55, XA=6, cast=2.5s, Omen=2, targetArea=false (fixes default 4.0s & CastLocation).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 2406u, HazardShape.Rect, 57.3f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xBF0u], priority: 10));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5.5f, entityDataId: 2004542u, dropActionId: 0u));
            // Restrict 2403u cleave to Avere Bravearm (0xBF3u) so crawlers (0xBF0u) never emit a 7.8y cone.
            ActivatePersistentComponent(new CleaveComponent(this, 2403u, HazardShape.Cone, 7.8f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0xBF3u], originAtTarget: false));
        }
    }
}
