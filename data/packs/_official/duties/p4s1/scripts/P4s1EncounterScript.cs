using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P4s1;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 801 for duty 'p4s1' (Territory 1009).
/// </summary>
public sealed class P4s1EncounterScript : MultiBossEncounterScript
{
    public const string Key = "p4s1";
    public const uint MapTerritoryId = 1009u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P4s1EncounterScript()
    {
        RegisterBoss(new P4S1Module(), [0x35FDu]);
        RegisterBoss(new P4S2Module(), [0x3600u]);
    }

    private sealed class P4S1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public P4S1Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Savage/P4S1Hesperos/P4S1.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
            b.Oid(0x35FDu, 10, isBoss: true);
        }
    }

    private sealed class P4S2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public P4S2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Savage/P4S2Hesperos/P4S2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
            b.Oid(0x3600u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 28280u, iconId: 0u));
        }
    }
}
