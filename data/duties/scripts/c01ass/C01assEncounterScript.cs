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
            : base(ArenaBoundsSpec.Unbounded())
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C01ASS/C010Trash/C010Trash1.cs
            // Unbounded reason: Irregular winding trash corridor X=[-405.66,-264.82] Z=[-114.93,-59.62] with 2 holes
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x3AD3u, 10, isBoss: true);
        }
    }

    private sealed class C011NSilkieModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C011NSilkieModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-335f, -155f), 29.5f, 29.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C01ASS/C011Silkie/C011Silkie.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-335f, -155f), 29.5f, 29.5f));
            b.Oid(0x39F2u, 10, isBoss: true);
        }
    }

    private sealed class C010NTrash2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private static readonly ArenaBoundsSpec BmrArena = ArenaBoundsSpec.CustomMultiDiff(new Vector2(-34.937f, -198.475f), 33.89f, 21.428f, [ArenaCutout.Rect(new Vector2(-35.5f, -207f), 3f, 4.19f), ArenaCutout.Rect(new Vector2(-35.5f, -189.9f), 3f, 4.19f), ArenaCutout.Rect(new Vector2(-17.51f, -198.5f), 4.98f, 13f), ArenaCutout.Rect(new Vector2(-52.5f, -198.5f), 4.98f, 13f), ArenaCutout.Rect(new Vector2(-69.3f, -185.3f), 1.5f, 1.5f), ArenaCutout.Rect(new Vector2(-69.3f, -211.801f), 1.5f, 1.5f), ArenaCutout.Rect(new Vector2(-52.5f, -220.201f), 1.5f, 1.5f), ArenaCutout.Rect(new Vector2(-17.4f, -220.201f), 1.5f, 1.5f), ArenaCutout.Rect(new Vector2(-0.8f, -211.777f), 1.5f, 1.5f), ArenaCutout.Rect(new Vector2(-0.791f, -185.378f), 1.5f, 1.5f), ArenaCutout.Rect(new Vector2(-17.5f, -176.801f), 1.5f, 1.5f), ArenaCutout.Rect(new Vector2(-35f, -176.801f), 1.5f, 1.5f), ArenaCutout.Rect(new Vector2(-52.4f, -176.801f), 1.5f, 1.5f), ArenaCutout.Rect(new Vector2(-43.2f, -220.2f), 1.942f, 1.942f), ArenaCutout.Rect(new Vector2(-27.1f, -220.2f), 1.942f, 1.942f)]);

        public C010NTrash2Module()
            : base(BmrArena)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C01ASS/C010Trash/C010Trash2.cs
            b.BaseArena(BmrArena);
            b.Oid(0x3AD7u, 10, isBoss: true);
        }
    }

    private sealed class C012NGladiatorModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C012NGladiatorModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-35f, -271f), 19.5f, 19.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C01ASS/C012Gladiator/C012Gladiator.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-35f, -271f), 19.5f, 19.5f));
            b.Oid(0x39A5u, 10, isBoss: true);
        }
    }

    private sealed class C013NShadowcasterModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C013NShadowcasterModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(289f, -105f), 24.5f, 29.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C01ASS/C013Shadowcaster/C013Shadowcaster.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(289f, -105f), 24.5f, 29.5f));
            b.Oid(0x39AAu, 10, isBoss: true);
        }
    }
}
