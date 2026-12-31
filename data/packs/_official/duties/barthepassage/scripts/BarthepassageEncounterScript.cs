using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Barthepassage;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1016 for duty 'barthepassage' (Territory 1246).
/// </summary>
public sealed class BarthepassageEncounterScript : MultiBossEncounterScript
{
    public const string Key = "barthepassage";
    public const uint MapTerritoryId = 1246u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public BarthepassageEncounterScript()
    {
        RegisterBoss(new ApyaahiTheArchitectModule(), [0x466Au]);
        RegisterBoss(new Trash2Module(), [0x4660u]);
        RegisterBoss(new Trash1Module(), [0x465Du]);
    }

    private sealed class ApyaahiTheArchitectModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public ApyaahiTheArchitectModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 379.27f), 24.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Quest/Role/BarThePassage/P3Apyaahi.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 379.27f), 24.5f));
            b.Oid(0x466Au, 10, isBoss: true);
            b.SimpleAoe(40914u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(40920u, HazardShape.Donut, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(40912u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 40927u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40922u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40916u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 40932u, 6f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 40930u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new KnockbackComponent(this, 40909u, 13f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class Trash2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Trash2Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 28.5f), 34.6f, 23.5f, 0f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Quest/Role/BarThePassage/P2Trash.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 28.5f), 34.6f, 23.5f, 0f));
            b.Oid(0x4660u, 10, isBoss: true);
            b.SimpleAoe(40906u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(40905u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(40904u, HazardShape.Cone, 9f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class Trash1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Trash1Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, -336.3f), 34.6f, 43.7f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Quest/Role/BarThePassage/P1Trash.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, -336.3f), 34.6f, 43.7f, 0f));
            b.Oid(0x465Du, 10, isBoss: true);
            b.SimpleAoe(40900u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(40901u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41787u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(40898u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(40896u, HazardShape.Rect, 15f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41960u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new TetherComponent(this, 84u, TetherMechanicKind.InterceptTether,
                actionId: 41125u, tanksOnlyIntercept: false, durationSec: 11f)
            { ProtectedTargetDataId = 0x465Du });
        }
    }
}
