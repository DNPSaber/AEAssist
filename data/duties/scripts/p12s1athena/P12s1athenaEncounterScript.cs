using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P12s1athena;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 943 for duty 'p12s1athena' (Territory 1154).
/// </summary>
public sealed class P12s1athenaEncounterScript : MultiBossEncounterScript
{
    public const string Key = "p12s1athena";
    public const uint MapTerritoryId = 1154u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P12s1athenaEncounterScript()
    {
        RegisterBoss(new P12S1AthenaModule(), [0x3F2Bu]);
        RegisterBoss(new P12S2PallasAthenaModule(), [0x3F35u]);
    }

    private sealed class P12S1AthenaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public P12S1AthenaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Savage/P12S1Athena/P12S1Athena.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
            b.Oid(0x3F2Bu, 10, isBoss: true);
            b.SimpleAoe(33518u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33546u, HazardShape.Cross, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33547u, HazardShape.Cross, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33539u, HazardShape.Rect, 120f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new TowerComponent(this, 33554u, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2002922u, dropActionId: 33526u));
        }
    }

    private sealed class P12S2PallasAthenaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public P12S2PallasAthenaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(100f, 95f), 20f, 15f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Savage/P12S2PallasAthena/P12S2PallasAthena.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 95f), 20f, 15f, 0f));
            b.Oid(0x3F35u, 10, isBoss: true);
            b.SimpleAoe(33569u, HazardShape.Circle, 19f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34435u, HazardShape.Circle, 19f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33613u, HazardShape.Donut, 30f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33584u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33576u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33587u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33596u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new TetherComponent(this, 9u, TetherMechanicKind.Chains, distanceYalms: 20f));
        }
    }
}
