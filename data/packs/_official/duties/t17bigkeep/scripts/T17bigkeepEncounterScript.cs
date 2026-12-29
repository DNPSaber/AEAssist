using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T17bigkeep;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 85 for duty 't17bigkeep' (Territory 396).
/// </summary>
public sealed class T17bigkeepEncounterScript : MultiBossEncounterScript
{
    public const string Key = "t17bigkeep";
    public const uint MapTerritoryId = 396u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T17bigkeepEncounterScript()
    {
        RegisterBoss(new T17GilgameshEnkiduModule(), [0xE24u]);
        RegisterBoss(new T17GilgameshModule(), [0xE25u]);
    }

    private sealed class T17GilgameshEnkiduModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public T17GilgameshEnkiduModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-128f, 0f), 23f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Trial/T17BigKeep/T17BigKeep.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-128f, 0f), 23f));
            b.Oid(0xE24u, 10, isBoss: true);
            b.SimpleAoe(3383u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3321u, HazardShape.Cone, 41.5f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3381u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3476u, HazardShape.Cone, 10f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 3320u, 6f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 3316u, 4f));
            ActivatePersistentComponent(new CleaveComponent(this, 3382u, HazardShape.Cone, 10f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }

    private sealed class T17GilgameshModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public T17GilgameshModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-25.6f, 0f), 21.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Trial/T17BigKeep/T17BigKeep.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-25.6f, 0f), 21.5f));
            b.Oid(0xE25u, 10, isBoss: true);
            b.SimpleAoe(3325u, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(3330u, HazardShape.Circle, 7.5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3329u, HazardShape.Rect, 41.5f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3327u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3339u, HazardShape.DonutSector, 8.5f, 4f, 0.785f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3513u, HazardShape.DonutSector, 8.5f, 4f, 0.785f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3349u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 3338u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 3512u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 3350u, HazardShape.Cone, 10f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }
}
