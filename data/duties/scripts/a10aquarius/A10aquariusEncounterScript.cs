using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A10aquarius;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1015 for duty 'a10aquarius' (Territory 1248).
/// </summary>
public sealed class A10aquariusEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a10aquarius";
    public const uint MapTerritoryId = 1248u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A10aquariusEncounterScript()
    {
        RegisterBoss(new A10VanguardPathfinderModule(), [0x4689u]);
        RegisterBoss(new A11PrisheModule(), [0x4673u]);
        RegisterBoss(new A10AquariusModule(), [0x468Fu]);
        RegisterBoss(new A12FafnirModule(), [0x41E5u]);
        RegisterBoss(new A10GroundskeeperModule(), [0x4691u]);
        RegisterBoss(new A10DespotModule(), [0x4692u]);
        RegisterBoss(new A13ArkAngelsModule(), [0x4685u]);
        RegisterBoss(new A14ShadowLordModule(), [0x4657u]);
    }

    private sealed class A10VanguardPathfinderModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A10VanguardPathfinderModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(802.28f, 621.41f), new Vector2(807.98f, 621.43f), new Vector2(808.32f, 621.98f), new Vector2(808.56f, 622.62f), new Vector2(808.64f, 623.2f), new Vector2(809.14f, 623.53f), new Vector2(810.36f, 624.09f), new Vector2(810.09f, 646.5f), new Vector2(810f, 647.29f), new Vector2(808.77f, 647.07f), new Vector2(808.08f, 647.17f), new Vector2(807.4f, 647.06f), new Vector2(806.74f, 647.02f), new Vector2(806.27f, 647.33f), new Vector2(806.01f, 647.89f), new Vector2(806.11f, 648.49f), new Vector2(806.03f, 649.7f), new Vector2(806.09f, 650.38f), new Vector2(806.01f, 651.1f), new Vector2(806.2f, 651.76f), new Vector2(806.13f, 652.28f), new Vector2(806.1f, 654.22f), new Vector2(806.01f, 654.95f), new Vector2(806.17f, 655.57f), new Vector2(806.07f, 656.1f), new Vector2(806.04f, 656.77f), new Vector2(806.14f, 657.43f), new Vector2(806f, 658.08f), new Vector2(806.21f, 658.65f), new Vector2(806.74f, 658.99f), new Vector2(807.37f, 659.25f), new Vector2(810.04f, 663.57f), new Vector2(810.94f, 665.41f), new Vector2(810.98f, 666.15f), new Vector2(810.72f, 666.58f), new Vector2(810.24f, 667.14f), new Vector2(809.71f, 667.65f), new Vector2(809.29f, 667.93f), new Vector2(808.83f, 668.14f), new Vector2(808.33f, 668.23f), new Vector2(792.56f, 668.1f), new Vector2(791.87f, 668.18f), new Vector2(791.4f, 667.68f), new Vector2(791.2f, 666.38f), new Vector2(791.52f, 658.97f), new Vector2(791.58f, 655.73f), new Vector2(791.53f, 655.03f), new Vector2(791.53f, 650.9f), new Vector2(791.59f, 647.85f), new Vector2(791.5f, 647.25f), new Vector2(791.14f, 646.8f), new Vector2(790.64f, 646.9f), new Vector2(790.1f, 644.4f), new Vector2(790.06f, 643.72f), new Vector2(790.36f, 638.9f), new Vector2(790.51f, 638.16f), new Vector2(791f, 638.04f), new Vector2(793.05f, 637.93f), new Vector2(793.69f, 637.85f), new Vector2(793.91f, 636.67f), new Vector2(793.78f, 636.05f), new Vector2(793.89f, 635.54f), new Vector2(793.99f, 634.85f), new Vector2(793.86f, 634.16f), new Vector2(794f, 633.46f), new Vector2(793.88f, 632.76f), new Vector2(793.99f, 632.05f), new Vector2(793.84f, 631.42f), new Vector2(793.32f, 631.02f), new Vector2(792.9f, 630.47f), new Vector2(792.26f, 630.45f), new Vector2(791.17f, 631.07f), new Vector2(790.72f, 630.82f), new Vector2(790.39f, 630.15f), new Vector2(790.12f, 629.47f), new Vector2(789.76f, 628.14f), new Vector2(789.53f, 627.49f), new Vector2(788.77f, 626.62f), new Vector2(788.84f, 625.36f), new Vector2(789.15f, 624.94f), new Vector2(790.4f, 624.3f), new Vector2(790.66f, 623.66f), new Vector2(790.86f, 623f), new Vector2(790.61f, 622.49f), new Vector2(791.1f, 622.42f), new Vector2(791.62f, 622.18f), new Vector2(791.71f, 621.53f), new Vector2(802.28f, 621.41f) }])))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A10Trash/A10VanguardPathfinder.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(802.28f, 621.41f), new Vector2(807.98f, 621.43f), new Vector2(808.32f, 621.98f), new Vector2(808.56f, 622.62f), new Vector2(808.64f, 623.2f), new Vector2(809.14f, 623.53f), new Vector2(810.36f, 624.09f), new Vector2(810.09f, 646.5f), new Vector2(810f, 647.29f), new Vector2(808.77f, 647.07f), new Vector2(808.08f, 647.17f), new Vector2(807.4f, 647.06f), new Vector2(806.74f, 647.02f), new Vector2(806.27f, 647.33f), new Vector2(806.01f, 647.89f), new Vector2(806.11f, 648.49f), new Vector2(806.03f, 649.7f), new Vector2(806.09f, 650.38f), new Vector2(806.01f, 651.1f), new Vector2(806.2f, 651.76f), new Vector2(806.13f, 652.28f), new Vector2(806.1f, 654.22f), new Vector2(806.01f, 654.95f), new Vector2(806.17f, 655.57f), new Vector2(806.07f, 656.1f), new Vector2(806.04f, 656.77f), new Vector2(806.14f, 657.43f), new Vector2(806f, 658.08f), new Vector2(806.21f, 658.65f), new Vector2(806.74f, 658.99f), new Vector2(807.37f, 659.25f), new Vector2(810.04f, 663.57f), new Vector2(810.94f, 665.41f), new Vector2(810.98f, 666.15f), new Vector2(810.72f, 666.58f), new Vector2(810.24f, 667.14f), new Vector2(809.71f, 667.65f), new Vector2(809.29f, 667.93f), new Vector2(808.83f, 668.14f), new Vector2(808.33f, 668.23f), new Vector2(792.56f, 668.1f), new Vector2(791.87f, 668.18f), new Vector2(791.4f, 667.68f), new Vector2(791.2f, 666.38f), new Vector2(791.52f, 658.97f), new Vector2(791.58f, 655.73f), new Vector2(791.53f, 655.03f), new Vector2(791.53f, 650.9f), new Vector2(791.59f, 647.85f), new Vector2(791.5f, 647.25f), new Vector2(791.14f, 646.8f), new Vector2(790.64f, 646.9f), new Vector2(790.1f, 644.4f), new Vector2(790.06f, 643.72f), new Vector2(790.36f, 638.9f), new Vector2(790.51f, 638.16f), new Vector2(791f, 638.04f), new Vector2(793.05f, 637.93f), new Vector2(793.69f, 637.85f), new Vector2(793.91f, 636.67f), new Vector2(793.78f, 636.05f), new Vector2(793.89f, 635.54f), new Vector2(793.99f, 634.85f), new Vector2(793.86f, 634.16f), new Vector2(794f, 633.46f), new Vector2(793.88f, 632.76f), new Vector2(793.99f, 632.05f), new Vector2(793.84f, 631.42f), new Vector2(793.32f, 631.02f), new Vector2(792.9f, 630.47f), new Vector2(792.26f, 630.45f), new Vector2(791.17f, 631.07f), new Vector2(790.72f, 630.82f), new Vector2(790.39f, 630.15f), new Vector2(790.12f, 629.47f), new Vector2(789.76f, 628.14f), new Vector2(789.53f, 627.49f), new Vector2(788.77f, 626.62f), new Vector2(788.84f, 625.36f), new Vector2(789.15f, 624.94f), new Vector2(790.4f, 624.3f), new Vector2(790.66f, 623.66f), new Vector2(790.86f, 623f), new Vector2(790.61f, 622.49f), new Vector2(791.1f, 622.42f), new Vector2(791.62f, 622.18f), new Vector2(791.71f, 621.53f), new Vector2(802.28f, 621.41f) }])));
            b.Oid(0x4689u, 10, isBoss: true);
            b.SimpleAoe(41655u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41652u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class A11PrisheModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A11PrisheModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(800f, 400f), 35f, 35f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A11Prishe/A11Prishe.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(800f, 400f), 35f, 35f));
            b.Oid(0x4673u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40954u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40935u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 40957u, iconId: 0u));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 40963u, 6f));
        }
    }

    private sealed class A10AquariusModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A10AquariusModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-500.62f, 686.9f), new Vector2(-488.18f, 686.93f), new Vector2(-487.84f, 687.31f), new Vector2(-486.66f, 692.24f), new Vector2(-486.41f, 692.91f), new Vector2(-486.06f, 693.39f), new Vector2(-485.44f, 693.68f), new Vector2(-484.78f, 693.9f), new Vector2(-484.23f, 693.88f), new Vector2(-483.59f, 693.9f), new Vector2(-480.66f, 695.16f), new Vector2(-480.22f, 695.71f), new Vector2(-479.84f, 696.3f), new Vector2(-479.5f, 696.92f), new Vector2(-479.12f, 697.34f), new Vector2(-478.2f, 697.35f), new Vector2(-477.91f, 697.76f), new Vector2(-477.59f, 698.37f), new Vector2(-476.07f, 700.72f), new Vector2(-475.56f, 700.98f), new Vector2(-464.2f, 704.92f), new Vector2(-463.56f, 705.24f), new Vector2(-458.68f, 709.03f), new Vector2(-458.32f, 709.38f), new Vector2(-457.22f, 713.11f), new Vector2(-457.24f, 713.61f), new Vector2(-457.07f, 714.32f), new Vector2(-456.68f, 714.95f), new Vector2(-456.19f, 715.26f), new Vector2(-454.18f, 714.85f), new Vector2(-453.68f, 714.95f), new Vector2(-448.72f, 717.64f), new Vector2(-448.27f, 717.94f), new Vector2(-444.88f, 722.85f), new Vector2(-444.73f, 723.49f), new Vector2(-443.43f, 730.36f), new Vector2(-444.69f, 733.44f), new Vector2(-444.82f, 734.02f), new Vector2(-444.15f, 735.16f), new Vector2(-443.76f, 735.55f), new Vector2(-443.1f, 735.49f), new Vector2(-442.39f, 735.61f), new Vector2(-442.13f, 736.93f), new Vector2(-442.16f, 737.62f), new Vector2(-442.11f, 738.17f), new Vector2(-441.69f, 738.71f), new Vector2(-441.24f, 739.2f), new Vector2(-440.67f, 739.3f), new Vector2(-439.24f, 739.22f), new Vector2(-438.54f, 739.33f), new Vector2(-437.9f, 739.51f), new Vector2(-437.42f, 739.71f), new Vector2(-433.91f, 742.8f), new Vector2(-434.46f, 743.21f), new Vector2(-435.71f, 745.24f), new Vector2(-435.96f, 745.8f), new Vector2(-436.01f, 746.41f), new Vector2(-435.86f, 746.91f), new Vector2(-435.83f, 747.6f), new Vector2(-435.72f, 748.18f), new Vector2(-435.13f, 748.4f), new Vector2(-434.46f, 748.58f), new Vector2(-433.86f, 748.5f), new Vector2(-433.33f, 748.05f), new Vector2(-433.42f, 748.68f), new Vector2(-432.75f, 750.65f), new Vector2(-432.29f, 751.12f), new Vector2(-430.76f, 752.48f), new Vector2(-430.36f, 753.07f), new Vector2(-430.21f, 753.73f), new Vector2(-430.14f, 754.4f), new Vector2(-430.09f, 755.74f), new Vector2(-429.92f, 756.36f), new Vector2(-429.66f, 756.92f), new Vector2(-429.09f, 757.09f), new Vector2(-425.81f, 757.17f), new Vector2(-425.3f, 757.29f), new Vector2(-424.32f, 758.13f), new Vector2(-423.78f, 758.47f), new Vector2(-423.17f, 758.54f), new Vector2(-421.4f, 757.99f), new Vector2(-420.84f, 757.7f), new Vector2(-420.62f, 757.01f), new Vector2(-419.25f, 756.78f), new Vector2(-418.77f, 757.05f), new Vector2(-416.59f, 758.49f), new Vector2(-415.96f, 758.7f), new Vector2(-415.33f, 758.8f), new Vector2(-414.81f, 758.35f), new Vector2(-414.45f, 757.76f), new Vector2(-414.6f, 757.12f), new Vector2(-414.96f, 756.62f), new Vector2(-415.24f, 756.1f), new Vector2(-411.42f, 755.46f), new Vector2(-410.77f, 755.64f), new Vector2(-410.14f, 755.88f), new Vector2(-409.01f, 756.23f), new Vector2(-409.3f, 759.38f), new Vector2(-409.32f, 760.07f), new Vector2(-407.32f, 764.18f), new Vector2(-407.06f, 764.83f), new Vector2(-405.69f, 770.83f), new Vector2(-402.62f, 778.61f), new Vector2(-402.54f, 779.34f), new Vector2(-404.95f, 792.13f), new Vector2(-404.88f, 792.77f), new Vector2(-403.92f, 794.71f), new Vector2(-404.14f, 810.99f), new Vector2(-403.93f, 815.01f), new Vector2(-412.73f, 817.93f), new Vector2(-413.45f, 818f), new Vector2(-427.66f, 817.49f), new Vector2(-428.17f, 817.69f), new Vector2(-429.68f, 822.64f), new Vector2(-429.97f, 823.22f), new Vector2(-431.56f, 825.26f), new Vector2(-432.02f, 825.68f), new Vector2(-432.24f, 825.13f), new Vector2(-439.69f, 821.71f), new Vector2(-440.34f, 821.33f), new Vector2(-440.26f, 820.77f), new Vector2(-440.05f, 820.31f), new Vector2(-439.57f, 819.75f), new Vector2(-438.55f, 818.8f), new Vector2(-436.36f, 816.11f), new Vector2(-436.1f, 815.58f), new Vector2(-437.12f, 802.89f), new Vector2(-443.22f, 794.68f), new Vector2(-443.57f, 786.54f), new Vector2(-441.28f, 772.63f), new Vector2(-441.09f, 772f), new Vector2(-439.51f, 770.54f), new Vector2(-439.04f, 770.02f), new Vector2(-438.72f, 769.42f), new Vector2(-438.92f, 768.84f), new Vector2(-439.31f, 768.31f), new Vector2(-439.91f, 768.12f), new Vector2(-440.55f, 767.85f), new Vector2(-441.14f, 764.48f), new Vector2(-441.09f, 763.75f), new Vector2(-440.8f, 761.66f), new Vector2(-441.05f, 761.09f), new Vector2(-440.93f, 759.67f), new Vector2(-440.93f, 758.95f), new Vector2(-441.22f, 758.38f), new Vector2(-446.26f, 750.17f), new Vector2(-446.79f, 749.85f), new Vector2(-447.17f, 749.25f), new Vector2(-447.33f, 748.6f), new Vector2(-448.51f, 748.28f), new Vector2(-449.12f, 747.96f), new Vector2(-449.59f, 747.54f), new Vector2(-450.1f, 747.35f), new Vector2(-451.23f, 748.07f), new Vector2(-451.84f, 748.27f), new Vector2(-452.81f, 748.98f), new Vector2(-456.82f, 751.19f), new Vector2(-468.09f, 752.08f), new Vector2(-468.62f, 752.04f), new Vector2(-468.02f, 743.77f), new Vector2(-468.1f, 743.06f), new Vector2(-469.6f, 735.88f), new Vector2(-469.96f, 735.35f), new Vector2(-486.77f, 718.37f), new Vector2(-491.67f, 715.35f), new Vector2(-497.16f, 715.52f), new Vector2(-497.7f, 715.1f), new Vector2(-500.81f, 712.09f), new Vector2(-501.05f, 711.64f), new Vector2(-502.98f, 705.53f), new Vector2(-503.24f, 704.97f), new Vector2(-503.82f, 704.9f), new Vector2(-505.33f, 704.92f), new Vector2(-505.74f, 704.59f), new Vector2(-506.99f, 702.21f), new Vector2(-506.76f, 701.71f), new Vector2(-503.9f, 698.73f), new Vector2(-503.63f, 698.19f), new Vector2(-503.54f, 697.49f), new Vector2(-503.31f, 696.83f), new Vector2(-503.55f, 696.32f), new Vector2(-504.41f, 695.37f), new Vector2(-504.92f, 695.35f), new Vector2(-506.16f, 695.72f), new Vector2(-506.72f, 695.68f), new Vector2(-505.95f, 688.81f), new Vector2(-505.83f, 688.18f), new Vector2(-505.76f, 687.58f), new Vector2(-505.52f, 686.9f), new Vector2(-500.62f, 686.9f) }])))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A10Trash/A10Aquarius.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-500.62f, 686.9f), new Vector2(-488.18f, 686.93f), new Vector2(-487.84f, 687.31f), new Vector2(-486.66f, 692.24f), new Vector2(-486.41f, 692.91f), new Vector2(-486.06f, 693.39f), new Vector2(-485.44f, 693.68f), new Vector2(-484.78f, 693.9f), new Vector2(-484.23f, 693.88f), new Vector2(-483.59f, 693.9f), new Vector2(-480.66f, 695.16f), new Vector2(-480.22f, 695.71f), new Vector2(-479.84f, 696.3f), new Vector2(-479.5f, 696.92f), new Vector2(-479.12f, 697.34f), new Vector2(-478.2f, 697.35f), new Vector2(-477.91f, 697.76f), new Vector2(-477.59f, 698.37f), new Vector2(-476.07f, 700.72f), new Vector2(-475.56f, 700.98f), new Vector2(-464.2f, 704.92f), new Vector2(-463.56f, 705.24f), new Vector2(-458.68f, 709.03f), new Vector2(-458.32f, 709.38f), new Vector2(-457.22f, 713.11f), new Vector2(-457.24f, 713.61f), new Vector2(-457.07f, 714.32f), new Vector2(-456.68f, 714.95f), new Vector2(-456.19f, 715.26f), new Vector2(-454.18f, 714.85f), new Vector2(-453.68f, 714.95f), new Vector2(-448.72f, 717.64f), new Vector2(-448.27f, 717.94f), new Vector2(-444.88f, 722.85f), new Vector2(-444.73f, 723.49f), new Vector2(-443.43f, 730.36f), new Vector2(-444.69f, 733.44f), new Vector2(-444.82f, 734.02f), new Vector2(-444.15f, 735.16f), new Vector2(-443.76f, 735.55f), new Vector2(-443.1f, 735.49f), new Vector2(-442.39f, 735.61f), new Vector2(-442.13f, 736.93f), new Vector2(-442.16f, 737.62f), new Vector2(-442.11f, 738.17f), new Vector2(-441.69f, 738.71f), new Vector2(-441.24f, 739.2f), new Vector2(-440.67f, 739.3f), new Vector2(-439.24f, 739.22f), new Vector2(-438.54f, 739.33f), new Vector2(-437.9f, 739.51f), new Vector2(-437.42f, 739.71f), new Vector2(-433.91f, 742.8f), new Vector2(-434.46f, 743.21f), new Vector2(-435.71f, 745.24f), new Vector2(-435.96f, 745.8f), new Vector2(-436.01f, 746.41f), new Vector2(-435.86f, 746.91f), new Vector2(-435.83f, 747.6f), new Vector2(-435.72f, 748.18f), new Vector2(-435.13f, 748.4f), new Vector2(-434.46f, 748.58f), new Vector2(-433.86f, 748.5f), new Vector2(-433.33f, 748.05f), new Vector2(-433.42f, 748.68f), new Vector2(-432.75f, 750.65f), new Vector2(-432.29f, 751.12f), new Vector2(-430.76f, 752.48f), new Vector2(-430.36f, 753.07f), new Vector2(-430.21f, 753.73f), new Vector2(-430.14f, 754.4f), new Vector2(-430.09f, 755.74f), new Vector2(-429.92f, 756.36f), new Vector2(-429.66f, 756.92f), new Vector2(-429.09f, 757.09f), new Vector2(-425.81f, 757.17f), new Vector2(-425.3f, 757.29f), new Vector2(-424.32f, 758.13f), new Vector2(-423.78f, 758.47f), new Vector2(-423.17f, 758.54f), new Vector2(-421.4f, 757.99f), new Vector2(-420.84f, 757.7f), new Vector2(-420.62f, 757.01f), new Vector2(-419.25f, 756.78f), new Vector2(-418.77f, 757.05f), new Vector2(-416.59f, 758.49f), new Vector2(-415.96f, 758.7f), new Vector2(-415.33f, 758.8f), new Vector2(-414.81f, 758.35f), new Vector2(-414.45f, 757.76f), new Vector2(-414.6f, 757.12f), new Vector2(-414.96f, 756.62f), new Vector2(-415.24f, 756.1f), new Vector2(-411.42f, 755.46f), new Vector2(-410.77f, 755.64f), new Vector2(-410.14f, 755.88f), new Vector2(-409.01f, 756.23f), new Vector2(-409.3f, 759.38f), new Vector2(-409.32f, 760.07f), new Vector2(-407.32f, 764.18f), new Vector2(-407.06f, 764.83f), new Vector2(-405.69f, 770.83f), new Vector2(-402.62f, 778.61f), new Vector2(-402.54f, 779.34f), new Vector2(-404.95f, 792.13f), new Vector2(-404.88f, 792.77f), new Vector2(-403.92f, 794.71f), new Vector2(-404.14f, 810.99f), new Vector2(-403.93f, 815.01f), new Vector2(-412.73f, 817.93f), new Vector2(-413.45f, 818f), new Vector2(-427.66f, 817.49f), new Vector2(-428.17f, 817.69f), new Vector2(-429.68f, 822.64f), new Vector2(-429.97f, 823.22f), new Vector2(-431.56f, 825.26f), new Vector2(-432.02f, 825.68f), new Vector2(-432.24f, 825.13f), new Vector2(-439.69f, 821.71f), new Vector2(-440.34f, 821.33f), new Vector2(-440.26f, 820.77f), new Vector2(-440.05f, 820.31f), new Vector2(-439.57f, 819.75f), new Vector2(-438.55f, 818.8f), new Vector2(-436.36f, 816.11f), new Vector2(-436.1f, 815.58f), new Vector2(-437.12f, 802.89f), new Vector2(-443.22f, 794.68f), new Vector2(-443.57f, 786.54f), new Vector2(-441.28f, 772.63f), new Vector2(-441.09f, 772f), new Vector2(-439.51f, 770.54f), new Vector2(-439.04f, 770.02f), new Vector2(-438.72f, 769.42f), new Vector2(-438.92f, 768.84f), new Vector2(-439.31f, 768.31f), new Vector2(-439.91f, 768.12f), new Vector2(-440.55f, 767.85f), new Vector2(-441.14f, 764.48f), new Vector2(-441.09f, 763.75f), new Vector2(-440.8f, 761.66f), new Vector2(-441.05f, 761.09f), new Vector2(-440.93f, 759.67f), new Vector2(-440.93f, 758.95f), new Vector2(-441.22f, 758.38f), new Vector2(-446.26f, 750.17f), new Vector2(-446.79f, 749.85f), new Vector2(-447.17f, 749.25f), new Vector2(-447.33f, 748.6f), new Vector2(-448.51f, 748.28f), new Vector2(-449.12f, 747.96f), new Vector2(-449.59f, 747.54f), new Vector2(-450.1f, 747.35f), new Vector2(-451.23f, 748.07f), new Vector2(-451.84f, 748.27f), new Vector2(-452.81f, 748.98f), new Vector2(-456.82f, 751.19f), new Vector2(-468.09f, 752.08f), new Vector2(-468.62f, 752.04f), new Vector2(-468.02f, 743.77f), new Vector2(-468.1f, 743.06f), new Vector2(-469.6f, 735.88f), new Vector2(-469.96f, 735.35f), new Vector2(-486.77f, 718.37f), new Vector2(-491.67f, 715.35f), new Vector2(-497.16f, 715.52f), new Vector2(-497.7f, 715.1f), new Vector2(-500.81f, 712.09f), new Vector2(-501.05f, 711.64f), new Vector2(-502.98f, 705.53f), new Vector2(-503.24f, 704.97f), new Vector2(-503.82f, 704.9f), new Vector2(-505.33f, 704.92f), new Vector2(-505.74f, 704.59f), new Vector2(-506.99f, 702.21f), new Vector2(-506.76f, 701.71f), new Vector2(-503.9f, 698.73f), new Vector2(-503.63f, 698.19f), new Vector2(-503.54f, 697.49f), new Vector2(-503.31f, 696.83f), new Vector2(-503.55f, 696.32f), new Vector2(-504.41f, 695.37f), new Vector2(-504.92f, 695.35f), new Vector2(-506.16f, 695.72f), new Vector2(-506.72f, 695.68f), new Vector2(-505.95f, 688.81f), new Vector2(-505.83f, 688.18f), new Vector2(-505.76f, 687.58f), new Vector2(-505.52f, 686.9f), new Vector2(-500.62f, 686.9f) }])));
            b.Oid(0x468Fu, 10, isBoss: true);
            b.SimpleAoe(41661u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41659u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41662u, HazardShape.Rect, 9f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41663u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41664u, HazardShape.Cone, 6f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41656u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41666u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 40648u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class A12FafnirModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A12FafnirModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-500f, 600f), 34.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A12Fafnir/A12Fafnir.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-500f, 600f), 34.5f));
            b.Oid(0x41E5u, 10, isBoss: true);
            b.SimpleAoe(40848u, HazardShape.Rect, 70f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(40846u, HazardShape.Rect, 70f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(40850u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(39874u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(39873u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(40858u, HazardShape.Cone, 30f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41116u, HazardShape.Circle, 24f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41114u, HazardShape.Cone, 80f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40817u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40854u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 40859u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 40851u, 8f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 4f, 0f, actionId: 40856u, iconId: 342u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x41E9u], priority: 10));
            ActivatePersistentComponent(new LineStackComponent(this, 568u, 40853u, lengthYalms: 70f, halfWidthYalms: 3f, durationSec: 8.2f, castActionId: 568u));
        }
    }

    private sealed class A10GroundskeeperModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A10GroundskeeperModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-544.28f, -642.15f), new Vector2(-532f, -635.01f), new Vector2(-531.47f, -634.52f), new Vector2(-531.58f, -634f), new Vector2(-547.79f, -595.87f), new Vector2(-547.82f, -595.32f), new Vector2(-547.35f, -594.98f), new Vector2(-540.15f, -590.75f), new Vector2(-539.65f, -590.89f), new Vector2(-539.18f, -591.4f), new Vector2(-538.53f, -591.64f), new Vector2(-537.86f, -591.57f), new Vector2(-537.24f, -591.23f), new Vector2(-536.73f, -590.77f), new Vector2(-536.21f, -590.77f), new Vector2(-535.82f, -591.17f), new Vector2(-534.22f, -593.87f), new Vector2(-533.85f, -594.25f), new Vector2(-527.45f, -590.48f), new Vector2(-527.2f, -590.03f), new Vector2(-536.88f, -573.6f), new Vector2(-537.56f, -573.69f), new Vector2(-542.02f, -576.35f), new Vector2(-542.42f, -576.67f), new Vector2(-542.22f, -577.99f), new Vector2(-542.21f, -579.29f), new Vector2(-542.15f, -579.95f), new Vector2(-541.99f, -580.59f), new Vector2(-541.93f, -581.16f), new Vector2(-542.37f, -581.51f), new Vector2(-542.93f, -581.83f), new Vector2(-543.46f, -582.21f), new Vector2(-543.83f, -582.79f), new Vector2(-543.9f, -583.51f), new Vector2(-543.68f, -584.12f), new Vector2(-544.01f, -584.68f), new Vector2(-551.02f, -588.81f), new Vector2(-551.57f, -589.06f), new Vector2(-552f, -588.72f), new Vector2(-565.78f, -571.07f), new Vector2(-566.46f, -571.14f), new Vector2(-578.6f, -578.84f), new Vector2(-578.47f, -579.48f), new Vector2(-575.19f, -583.67f), new Vector2(-574.69f, -584.13f), new Vector2(-574.19f, -584.46f), new Vector2(-573.85f, -584.98f), new Vector2(-573.74f, -585.58f), new Vector2(-573.98f, -586.06f), new Vector2(-577.9f, -589.12f), new Vector2(-578.21f, -589.54f), new Vector2(-575.7f, -592.76f), new Vector2(-575.24f, -593.01f), new Vector2(-572.97f, -591.23f), new Vector2(-571.98f, -590.14f), new Vector2(-571.43f, -589.78f), new Vector2(-570.76f, -589.62f), new Vector2(-570.3f, -589.94f), new Vector2(-564.43f, -597.37f), new Vector2(-564.35f, -597.92f), new Vector2(-564.71f, -598.33f), new Vector2(-568.95f, -600.82f), new Vector2(-569.28f, -601.23f), new Vector2(-567.14f, -604.83f), new Vector2(-566.46f, -604.8f), new Vector2(-565.21f, -604.06f), new Vector2(-564.32f, -603.14f), new Vector2(-563.89f, -602.73f), new Vector2(-563.4f, -602.37f), new Vector2(-562.83f, -602.15f), new Vector2(-562.26f, -602.15f), new Vector2(-561.68f, -602.32f), new Vector2(-561.05f, -603.42f), new Vector2(-557.61f, -611.37f), new Vector2(-557.63f, -611.93f), new Vector2(-558.2f, -612.25f), new Vector2(-562.33f, -614f), new Vector2(-562.88f, -614.49f), new Vector2(-561.34f, -618.12f), new Vector2(-561.07f, -618.57f), new Vector2(-557.2f, -616.93f), new Vector2(-556.69f, -616.59f), new Vector2(-556.17f, -616.37f), new Vector2(-555.61f, -616.44f), new Vector2(-555.32f, -616.94f), new Vector2(-544.54f, -642.34f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A10Trash/A10Groundskeeper.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-544.28f, -642.15f), new Vector2(-532f, -635.01f), new Vector2(-531.47f, -634.52f), new Vector2(-531.58f, -634f), new Vector2(-547.79f, -595.87f), new Vector2(-547.82f, -595.32f), new Vector2(-547.35f, -594.98f), new Vector2(-540.15f, -590.75f), new Vector2(-539.65f, -590.89f), new Vector2(-539.18f, -591.4f), new Vector2(-538.53f, -591.64f), new Vector2(-537.86f, -591.57f), new Vector2(-537.24f, -591.23f), new Vector2(-536.73f, -590.77f), new Vector2(-536.21f, -590.77f), new Vector2(-535.82f, -591.17f), new Vector2(-534.22f, -593.87f), new Vector2(-533.85f, -594.25f), new Vector2(-527.45f, -590.48f), new Vector2(-527.2f, -590.03f), new Vector2(-536.88f, -573.6f), new Vector2(-537.56f, -573.69f), new Vector2(-542.02f, -576.35f), new Vector2(-542.42f, -576.67f), new Vector2(-542.22f, -577.99f), new Vector2(-542.21f, -579.29f), new Vector2(-542.15f, -579.95f), new Vector2(-541.99f, -580.59f), new Vector2(-541.93f, -581.16f), new Vector2(-542.37f, -581.51f), new Vector2(-542.93f, -581.83f), new Vector2(-543.46f, -582.21f), new Vector2(-543.83f, -582.79f), new Vector2(-543.9f, -583.51f), new Vector2(-543.68f, -584.12f), new Vector2(-544.01f, -584.68f), new Vector2(-551.02f, -588.81f), new Vector2(-551.57f, -589.06f), new Vector2(-552f, -588.72f), new Vector2(-565.78f, -571.07f), new Vector2(-566.46f, -571.14f), new Vector2(-578.6f, -578.84f), new Vector2(-578.47f, -579.48f), new Vector2(-575.19f, -583.67f), new Vector2(-574.69f, -584.13f), new Vector2(-574.19f, -584.46f), new Vector2(-573.85f, -584.98f), new Vector2(-573.74f, -585.58f), new Vector2(-573.98f, -586.06f), new Vector2(-577.9f, -589.12f), new Vector2(-578.21f, -589.54f), new Vector2(-575.7f, -592.76f), new Vector2(-575.24f, -593.01f), new Vector2(-572.97f, -591.23f), new Vector2(-571.98f, -590.14f), new Vector2(-571.43f, -589.78f), new Vector2(-570.76f, -589.62f), new Vector2(-570.3f, -589.94f), new Vector2(-564.43f, -597.37f), new Vector2(-564.35f, -597.92f), new Vector2(-564.71f, -598.33f), new Vector2(-568.95f, -600.82f), new Vector2(-569.28f, -601.23f), new Vector2(-567.14f, -604.83f), new Vector2(-566.46f, -604.8f), new Vector2(-565.21f, -604.06f), new Vector2(-564.32f, -603.14f), new Vector2(-563.89f, -602.73f), new Vector2(-563.4f, -602.37f), new Vector2(-562.83f, -602.15f), new Vector2(-562.26f, -602.15f), new Vector2(-561.68f, -602.32f), new Vector2(-561.05f, -603.42f), new Vector2(-557.61f, -611.37f), new Vector2(-557.63f, -611.93f), new Vector2(-558.2f, -612.25f), new Vector2(-562.33f, -614f), new Vector2(-562.88f, -614.49f), new Vector2(-561.34f, -618.12f), new Vector2(-561.07f, -618.57f), new Vector2(-557.2f, -616.93f), new Vector2(-556.69f, -616.59f), new Vector2(-556.17f, -616.37f), new Vector2(-555.61f, -616.44f), new Vector2(-555.32f, -616.94f), new Vector2(-544.54f, -642.34f) }])));
            b.Oid(0x4691u, 10, isBoss: true);
            b.SimpleAoe(41670u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new Gaze(this, 41667u, invertLookAt: false));
        }
    }

    private sealed class A10DespotModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A10DespotModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-585.1f, -640.25f), new Vector2(-584.42f, -640.14f), new Vector2(-556.15f, -628.13f), new Vector2(-556.17f, -627.43f), new Vector2(-556.81f, -626.37f), new Vector2(-556.72f, -625.74f), new Vector2(-556.38f, -624.57f), new Vector2(-555.35f, -623.79f), new Vector2(-554.92f, -623.21f), new Vector2(-556.88f, -618.59f), new Vector2(-556.76f, -618.1f), new Vector2(-532.93f, -607.98f), new Vector2(-532.34f, -607.67f), new Vector2(-531.78f, -607.29f), new Vector2(-531.16f, -607.05f), new Vector2(-530.49f, -606.98f), new Vector2(-530.01f, -607.45f), new Vector2(-526.74f, -615.15f), new Vector2(-526.43f, -615.55f), new Vector2(-504f, -606.01f), new Vector2(-503.69f, -605.41f), new Vector2(-503.74f, -604.11f), new Vector2(-503.65f, -603.47f), new Vector2(-503.43f, -602.86f), new Vector2(-503.01f, -602.43f), new Vector2(-502.58f, -601.89f), new Vector2(-502.1f, -601.59f), new Vector2(-501.41f, -601.61f), new Vector2(-500.72f, -601.68f), new Vector2(-500.05f, -601.82f), new Vector2(-499.4f, -602.04f), new Vector2(-497.02f, -603.35f), new Vector2(-495.18f, -607.55f), new Vector2(-494.72f, -608.11f), new Vector2(-493.47f, -608.77f), new Vector2(-493.13f, -608.34f), new Vector2(-492.9f, -607.7f), new Vector2(-492.78f, -607.07f), new Vector2(-492.47f, -606.51f), new Vector2(-491.09f, -605.03f), new Vector2(-490.59f, -604.6f), new Vector2(-490f, -604.29f), new Vector2(-489.34f, -604.14f), new Vector2(-488.75f, -604.33f), new Vector2(-484f, -607.26f), new Vector2(-483.55f, -607.67f), new Vector2(-482.54f, -610.05f), new Vector2(-481.96f, -610.45f), new Vector2(-480.12f, -611.24f), new Vector2(-475.91f, -614.53f), new Vector2(-475.99f, -613.97f), new Vector2(-481.73f, -600.44f), new Vector2(-482.11f, -599.84f), new Vector2(-482.62f, -599.44f), new Vector2(-483.05f, -598.99f), new Vector2(-483.28f, -598.38f), new Vector2(-483.22f, -597.79f), new Vector2(-482.95f, -597.2f), new Vector2(-482.4f, -596.83f), new Vector2(-482.56f, -596.32f), new Vector2(-492.75f, -573.42f), new Vector2(-492.65f, -572.93f), new Vector2(-487.62f, -569.97f), new Vector2(-487.26f, -569.61f), new Vector2(-487.45f, -566.88f), new Vector2(-487.39f, -566.19f), new Vector2(-487.2f, -565.48f), new Vector2(-486.95f, -564.82f), new Vector2(-486.64f, -564.13f), new Vector2(-486.01f, -561.99f), new Vector2(-485.78f, -561.53f), new Vector2(-485.22f, -560.66f), new Vector2(-485f, -560f), new Vector2(-498.54f, -538.05f), new Vector2(-499.21f, -537.84f), new Vector2(-507.26f, -536.82f), new Vector2(-507.98f, -536.85f), new Vector2(-509.25f, -538.49f), new Vector2(-509.72f, -538.95f), new Vector2(-510.24f, -539.05f), new Vector2(-511.53f, -538.97f), new Vector2(-512.14f, -538.89f), new Vector2(-512.7f, -538.69f), new Vector2(-513.01f, -538.17f), new Vector2(-513.51f, -537.7f), new Vector2(-517.45f, -535.31f), new Vector2(-519.94f, -532.16f), new Vector2(-520.52f, -531.83f), new Vector2(-521.18f, -531.89f), new Vector2(-521.83f, -532.08f), new Vector2(-522.41f, -532.45f), new Vector2(-525.15f, -535.26f), new Vector2(-525.61f, -535.68f), new Vector2(-526.13f, -535.99f), new Vector2(-526.7f, -536.2f), new Vector2(-527.37f, -536.27f), new Vector2(-527.91f, -536.18f), new Vector2(-530.31f, -533.18f), new Vector2(-530.6f, -532.66f), new Vector2(-530.63f, -532.02f), new Vector2(-543.41f, -515.55f), new Vector2(-544.1f, -515.68f), new Vector2(-555.29f, -524.27f), new Vector2(-555.32f, -524.91f), new Vector2(-543.33f, -540.26f), new Vector2(-542.97f, -540.82f), new Vector2(-541.82f, -541.41f), new Vector2(-540.94f, -542.3f), new Vector2(-539.96f, -543.1f), new Vector2(-539.51f, -543.54f), new Vector2(-539.23f, -544.06f), new Vector2(-539.07f, -544.64f), new Vector2(-539.1f, -545.25f), new Vector2(-539.21f, -545.86f), new Vector2(-539.63f, -546.23f), new Vector2(-542.42f, -547.97f), new Vector2(-543.03f, -548.24f), new Vector2(-545.06f, -548.75f), new Vector2(-546.33f, -548.68f), new Vector2(-546.94f, -548.49f), new Vector2(-547.44f, -548.05f), new Vector2(-550.57f, -546.55f), new Vector2(-551.17f, -546.91f), new Vector2(-552.21f, -547.72f), new Vector2(-554.33f, -565.17f), new Vector2(-554.29f, -565.67f), new Vector2(-553.44f, -567.42f), new Vector2(-553.24f, -568f), new Vector2(-553.48f, -568.46f), new Vector2(-575f, -585.35f), new Vector2(-575.48f, -585.85f), new Vector2(-576.07f, -585.86f), new Vector2(-576.48f, -585.42f), new Vector2(-579.7f, -581.35f), new Vector2(-580.39f, -581.19f), new Vector2(-581.01f, -581.22f), new Vector2(-581.59f, -580.82f), new Vector2(-582.12f, -580.35f), new Vector2(-582.41f, -579.83f), new Vector2(-582.31f, -579.14f), new Vector2(-581.86f, -578.57f), new Vector2(-585.24f, -574.25f), new Vector2(-585.66f, -573.94f), new Vector2(-592.4f, -579.21f), new Vector2(-592.88f, -579.69f), new Vector2(-593.98f, -580.42f), new Vector2(-594.46f, -580.26f), new Vector2(-596.61f, -577.68f), new Vector2(-608.31f, -586.89f), new Vector2(-608.07f, -587.53f), new Vector2(-591f, -609.36f), new Vector2(-590.71f, -609.86f), new Vector2(-593.18f, -623.19f), new Vector2(-589.12f, -632.73f), new Vector2(-588.73f, -633.32f), new Vector2(-588.21f, -633.36f), new Vector2(-587.48f, -633.3f), new Vector2(-586.78f, -633.16f), new Vector2(-584.14f, -632.28f), new Vector2(-583.52f, -632.53f), new Vector2(-583.31f, -633.17f), new Vector2(-583.26f, -633.79f), new Vector2(-583.79f, -634.2f), new Vector2(-585.11f, -634.48f), new Vector2(-585.79f, -634.7f), new Vector2(-586.45f, -635.02f), new Vector2(-587.01f, -635.5f), new Vector2(-587.48f, -636.06f), new Vector2(-587.43f, -636.72f), new Vector2(-586.1f, -639.84f), new Vector2(-585.55f, -640.25f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A10Trash/A10Despot.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-585.1f, -640.25f), new Vector2(-584.42f, -640.14f), new Vector2(-556.15f, -628.13f), new Vector2(-556.17f, -627.43f), new Vector2(-556.81f, -626.37f), new Vector2(-556.72f, -625.74f), new Vector2(-556.38f, -624.57f), new Vector2(-555.35f, -623.79f), new Vector2(-554.92f, -623.21f), new Vector2(-556.88f, -618.59f), new Vector2(-556.76f, -618.1f), new Vector2(-532.93f, -607.98f), new Vector2(-532.34f, -607.67f), new Vector2(-531.78f, -607.29f), new Vector2(-531.16f, -607.05f), new Vector2(-530.49f, -606.98f), new Vector2(-530.01f, -607.45f), new Vector2(-526.74f, -615.15f), new Vector2(-526.43f, -615.55f), new Vector2(-504f, -606.01f), new Vector2(-503.69f, -605.41f), new Vector2(-503.74f, -604.11f), new Vector2(-503.65f, -603.47f), new Vector2(-503.43f, -602.86f), new Vector2(-503.01f, -602.43f), new Vector2(-502.58f, -601.89f), new Vector2(-502.1f, -601.59f), new Vector2(-501.41f, -601.61f), new Vector2(-500.72f, -601.68f), new Vector2(-500.05f, -601.82f), new Vector2(-499.4f, -602.04f), new Vector2(-497.02f, -603.35f), new Vector2(-495.18f, -607.55f), new Vector2(-494.72f, -608.11f), new Vector2(-493.47f, -608.77f), new Vector2(-493.13f, -608.34f), new Vector2(-492.9f, -607.7f), new Vector2(-492.78f, -607.07f), new Vector2(-492.47f, -606.51f), new Vector2(-491.09f, -605.03f), new Vector2(-490.59f, -604.6f), new Vector2(-490f, -604.29f), new Vector2(-489.34f, -604.14f), new Vector2(-488.75f, -604.33f), new Vector2(-484f, -607.26f), new Vector2(-483.55f, -607.67f), new Vector2(-482.54f, -610.05f), new Vector2(-481.96f, -610.45f), new Vector2(-480.12f, -611.24f), new Vector2(-475.91f, -614.53f), new Vector2(-475.99f, -613.97f), new Vector2(-481.73f, -600.44f), new Vector2(-482.11f, -599.84f), new Vector2(-482.62f, -599.44f), new Vector2(-483.05f, -598.99f), new Vector2(-483.28f, -598.38f), new Vector2(-483.22f, -597.79f), new Vector2(-482.95f, -597.2f), new Vector2(-482.4f, -596.83f), new Vector2(-482.56f, -596.32f), new Vector2(-492.75f, -573.42f), new Vector2(-492.65f, -572.93f), new Vector2(-487.62f, -569.97f), new Vector2(-487.26f, -569.61f), new Vector2(-487.45f, -566.88f), new Vector2(-487.39f, -566.19f), new Vector2(-487.2f, -565.48f), new Vector2(-486.95f, -564.82f), new Vector2(-486.64f, -564.13f), new Vector2(-486.01f, -561.99f), new Vector2(-485.78f, -561.53f), new Vector2(-485.22f, -560.66f), new Vector2(-485f, -560f), new Vector2(-498.54f, -538.05f), new Vector2(-499.21f, -537.84f), new Vector2(-507.26f, -536.82f), new Vector2(-507.98f, -536.85f), new Vector2(-509.25f, -538.49f), new Vector2(-509.72f, -538.95f), new Vector2(-510.24f, -539.05f), new Vector2(-511.53f, -538.97f), new Vector2(-512.14f, -538.89f), new Vector2(-512.7f, -538.69f), new Vector2(-513.01f, -538.17f), new Vector2(-513.51f, -537.7f), new Vector2(-517.45f, -535.31f), new Vector2(-519.94f, -532.16f), new Vector2(-520.52f, -531.83f), new Vector2(-521.18f, -531.89f), new Vector2(-521.83f, -532.08f), new Vector2(-522.41f, -532.45f), new Vector2(-525.15f, -535.26f), new Vector2(-525.61f, -535.68f), new Vector2(-526.13f, -535.99f), new Vector2(-526.7f, -536.2f), new Vector2(-527.37f, -536.27f), new Vector2(-527.91f, -536.18f), new Vector2(-530.31f, -533.18f), new Vector2(-530.6f, -532.66f), new Vector2(-530.63f, -532.02f), new Vector2(-543.41f, -515.55f), new Vector2(-544.1f, -515.68f), new Vector2(-555.29f, -524.27f), new Vector2(-555.32f, -524.91f), new Vector2(-543.33f, -540.26f), new Vector2(-542.97f, -540.82f), new Vector2(-541.82f, -541.41f), new Vector2(-540.94f, -542.3f), new Vector2(-539.96f, -543.1f), new Vector2(-539.51f, -543.54f), new Vector2(-539.23f, -544.06f), new Vector2(-539.07f, -544.64f), new Vector2(-539.1f, -545.25f), new Vector2(-539.21f, -545.86f), new Vector2(-539.63f, -546.23f), new Vector2(-542.42f, -547.97f), new Vector2(-543.03f, -548.24f), new Vector2(-545.06f, -548.75f), new Vector2(-546.33f, -548.68f), new Vector2(-546.94f, -548.49f), new Vector2(-547.44f, -548.05f), new Vector2(-550.57f, -546.55f), new Vector2(-551.17f, -546.91f), new Vector2(-552.21f, -547.72f), new Vector2(-554.33f, -565.17f), new Vector2(-554.29f, -565.67f), new Vector2(-553.44f, -567.42f), new Vector2(-553.24f, -568f), new Vector2(-553.48f, -568.46f), new Vector2(-575f, -585.35f), new Vector2(-575.48f, -585.85f), new Vector2(-576.07f, -585.86f), new Vector2(-576.48f, -585.42f), new Vector2(-579.7f, -581.35f), new Vector2(-580.39f, -581.19f), new Vector2(-581.01f, -581.22f), new Vector2(-581.59f, -580.82f), new Vector2(-582.12f, -580.35f), new Vector2(-582.41f, -579.83f), new Vector2(-582.31f, -579.14f), new Vector2(-581.86f, -578.57f), new Vector2(-585.24f, -574.25f), new Vector2(-585.66f, -573.94f), new Vector2(-592.4f, -579.21f), new Vector2(-592.88f, -579.69f), new Vector2(-593.98f, -580.42f), new Vector2(-594.46f, -580.26f), new Vector2(-596.61f, -577.68f), new Vector2(-608.31f, -586.89f), new Vector2(-608.07f, -587.53f), new Vector2(-591f, -609.36f), new Vector2(-590.71f, -609.86f), new Vector2(-593.18f, -623.19f), new Vector2(-589.12f, -632.73f), new Vector2(-588.73f, -633.32f), new Vector2(-588.21f, -633.36f), new Vector2(-587.48f, -633.3f), new Vector2(-586.78f, -633.16f), new Vector2(-584.14f, -632.28f), new Vector2(-583.52f, -632.53f), new Vector2(-583.31f, -633.17f), new Vector2(-583.26f, -633.79f), new Vector2(-583.79f, -634.2f), new Vector2(-585.11f, -634.48f), new Vector2(-585.79f, -634.7f), new Vector2(-586.45f, -635.02f), new Vector2(-587.01f, -635.5f), new Vector2(-587.48f, -636.06f), new Vector2(-587.43f, -636.72f), new Vector2(-586.1f, -639.84f), new Vector2(-585.55f, -640.25f) }])));
            b.Oid(0x4692u, 10, isBoss: true);
            b.SimpleAoe(41672u, HazardShape.Cone, 6f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41699u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 41698u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 41698u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 40650u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: true));
        }
    }

    private sealed class A13ArkAngelsModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A13ArkAngelsModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(865f, -820f), 34.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A13ArkAngels/A13ArkAngels.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(865f, -820f), 34.5f));
            b.Oid(0x4685u, 10, isBoss: true);
            b.SimpleAoe(41092u, HazardShape.Cross, 50f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41085u, HazardShape.Donut, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41084u, HazardShape.Cone, 40f, 0.349f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41083u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41081u, HazardShape.Rect, 50f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41097u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41093u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41109u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 0u, statusId: 4410u, severity: 2, hintCode: "invincible");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 41098u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 41275u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new StackWithIconComponent(this, 305u, 41096u, 6f, durationSec: 5.8f));
            ActivatePersistentComponent(new KnockbackComponent(this, 41069u, 16f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new TetherComponent(this, 293u, TetherMechanicKind.StretchTether, distanceYalms: 10f));
            ActivatePersistentComponent(new Gaze(this, 41082u, invertLookAt: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 41079u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        }
    }

    private sealed class A14ShadowLordModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A14ShadowLordModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(150f, 800f), 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A14ShadowLord/A14ShadowLord.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(150f, 800f), 30f));
            b.Oid(0x4657u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41144u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40778u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40779u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40809u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40806u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 41335u, 6f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 100f, 4f, actionId: 40808u, iconId: 471u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new StackWithIconComponent(this, 545u, 41900u, 5f, durationSec: 9.2f));
        }
    }
}
