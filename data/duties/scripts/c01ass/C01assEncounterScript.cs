using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.C01ass;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 878 for duty 'c01ass' (Territory 1075).
/// </summary>
public sealed class C01assEncounterScript : MultiBossEncounterScript
{
    public const string Key = "c01ass";
    public const uint MapTerritoryId = 1075u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public C01assEncounterScript()
    {
        RegisterBoss(new C010NTrash1Module(), [0x3AD3u]);
        RegisterBoss(new C011NSilkieModule(), [0x39F2u]);
        RegisterBoss(new C010NTrash2Module(), [0x3AD7u]);
        RegisterBoss(new C012NGladiatorModule(), [0x39A5u]);
        RegisterBoss(new C013NShadowcasterModule(), [0x39AAu]);
    }

    private sealed class C010NTrash1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C010NTrash1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C01ASS/C010Trash/C010Trash1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
            b.Oid(0x3AD3u, 10, isBoss: true);
        }
    }

    private sealed class C011NSilkieModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C011NSilkieModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C01ASS/C011Silkie/C011Silkie.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
            b.Oid(0x39F2u, 10, isBoss: true);
        }
    }

    private sealed class C010NTrash2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C010NTrash2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C01ASS/C010Trash/C010Trash2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
            b.Oid(0x3AD7u, 10, isBoss: true);
        }
    }

    private sealed class C012NGladiatorModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C012NGladiatorModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C01ASS/C012Gladiator/C012Gladiator.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
            b.Oid(0x39A5u, 10, isBoss: true);
        }
    }

    private sealed class C013NShadowcasterModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C013NShadowcasterModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C01ASS/C013Shadowcaster/C013Shadowcaster.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
            b.Oid(0x39AAu, 10, isBoss: true);
        }
    }
}
