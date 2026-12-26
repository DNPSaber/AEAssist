using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.DF1d11037;

/// <summary>
/// Generated from BossModReborn CFC 2 for duty 'd_f1d1_1037' (Territory 1037).
/// </summary>
public sealed class DF1d11037EncounterScript : MultiBossEncounterScript
{
    public const string Key = "d_f1d1_1037";
    public const uint MapTerritoryId = 1037u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DF1d11037EncounterScript()
    {
        RegisterBoss(new D022GalvanthTheDominatorModule(), [0x4Cu]);
        RegisterBoss(new D021VoidSoulcounterModule(), [0x237u]);
    }

    private sealed class D022GalvanthTheDominatorModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D022GalvanthTheDominatorModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-52.765f, -12.789f), 18f))
        {
            RegisterComponents();
        }


        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-52.765f, -12.789f), 18f));
            b.SimpleAoe(987u, HazardShape.Circle, 9.95f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D02TamTaraDeepcroft/D022GalvanthTheDominator.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x7Du], priority: 20, reasonCode: "inconspicuous_imp"));
        }
    }

    private sealed class D021VoidSoulcounterModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D021VoidSoulcounterModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }


        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Unbounded reason: Multi-room dynamic arena: 3 separate custom polygons selected by primary.PosRot.X
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.SimpleAoe(912u, HazardShape.Cone, 7f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D02TamTaraDeepcroft/D021VoidSoulcounter.cs
        }
    }
}
