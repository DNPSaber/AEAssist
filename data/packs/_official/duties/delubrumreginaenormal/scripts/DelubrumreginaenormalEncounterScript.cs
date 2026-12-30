using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Delubrumreginaenormal;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 760 for duty 'delubrumreginaenormal' (Territory 936).
/// Backfilled across all 6 DRN bosses (Dahu, Phantom, TrinitySeeker, QueensGuard, TrinityAvowed, Queen).
/// </summary>
public sealed class DelubrumreginaenormalEncounterScript : MultiBossEncounterScript
{
    public const string Key = "delubrumreginaenormal";
    public const uint MapTerritoryId = 936u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DelubrumreginaenormalEncounterScript()
    {
        RegisterBoss(new DRN2DahuModule(), [0x30A6u]);
        RegisterBoss(new DRN4PhantomModule(), [0x30ACu]);
        RegisterBoss(new DRN1TrinitySeekerModule(), [0x3131u]);
        RegisterBoss(new DRN3QueensGuardModule(), [0x30BAu]);
        RegisterBoss(new DRN5TrinityAvowedModule(), [0x30E6u]);
        RegisterBoss(new DRN6QueenModule(), [0x310Bu]);
    }

    private sealed class DRN2DahuModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private static readonly ArenaBoundsSpec BmrArena = ArenaBoundsSpec.CustomMultiDiff(new Vector2(82f, 138f), 29.5f, 0f, [ArenaCutout.Rect(new Vector2(82f, 108.233f), 20f, 1.25f), ArenaCutout.Rect(new Vector2(82f, 167.738f), 20f, 1.25f)]);

        public DRN2DahuModule()
            : base(BmrArena)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Foray/DelubrumReginaeNormal/DRN2Dahu/DRN2.cs
            b.BaseArena(BmrArena);
            b.Oid(0x30A6u, 10, isBoss: true);

            // Existing verified SimpleAOEs
            b.SimpleAoe(22365u, HazardShape.Cone, 10f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22367u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22359u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22358u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(22373u, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22372u, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(22364u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // Left/Right Sided Shockwaves (20y 180-deg cones -> halfAngle 1.571)
            b.SimpleAoe(22368u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22369u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22370u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22371u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // Firebreathe rotating cone (60y 90-deg -> halfAngle 0.785)
            b.Action(22361u, 100); // FirebreatheRotationVisual
            b.SimpleAoe(22362u, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.Icon(167u, 101); // RotateCW
            b.Icon(168u, 102); // RotateCCW
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 10f, 0.785f, actionId: 22374u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new KnockbackComponent(this, 22357u, 30f, isRadial: true, ignoreImmunity: true, isDrawIn: false));
        }
    }

    private sealed class DRN4PhantomModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public DRN4PhantomModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(202f, -374f), 23.5f, 29.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Foray/DelubrumReginaeNormal/DRN4Phantom/DRN4.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(202f, -374f), 23.5f, 29.5f));
            b.Oid(0x30ACu, 10, isBoss: true);

            // Existing verified SimpleAOEs & hints
            b.SimpleAoe(22437u, HazardShape.Rect, 50f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22449u, HazardShape.Cone, 45f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 22447u, statusId: 0u, severity: 3, hintCode: "raidwide");

            // SwirlingMiasma (5-19 donut)
            b.SimpleAoe(22441u, HazardShape.Donut, 19f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22442u, HazardShape.Donut, 19f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 22444u, 30f, isRadial: false, ignoreImmunity: true, isDrawIn: false));
        }
    }

    private sealed class DRN1TrinitySeekerModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private static readonly ArenaBoundsSpec BmrArena = ArenaBoundsSpec.FromComplexPolygon(BuildTrinitySeekerArena());

        private static ComplexPolygonArena BuildTrinitySeekerArena()
        {
            var center = new Vector2(0f, 278f);
            var outer = BuildCircleRing(center, 30f, 48);
            var holes = new Vector2[6][];
            const float degToRad = MathF.PI / 180f;
            for (var i = 0; i < 4; i++)
                holes[i] = BuildDonutSegmentRing(center, 19.2f, 21.107f, (45f + (90f * i)) * degToRad, 22.5f * degToRad, 6);
            holes[4] = BuildRectRing(new Vector2(0f, 248f), 7.5f, 0.75f);
            holes[5] = BuildRectRing(new Vector2(0f, 307.85f), 7.5f, 0.75f);
            return ComplexPolygonArena.Create([outer], holes);
        }

        private static Vector2[] BuildCircleRing(Vector2 center, float radius, int sides)
        {
            var ring = new Vector2[sides];
            var step = (MathF.PI * 2f) / sides;
            for (var i = 0; i < sides; i++)
            {
                var (sin, cos) = MathF.SinCos(i * step);
                ring[i] = new Vector2(center.X + (radius * sin), center.Y + (radius * cos));
            }
            return ring;
        }

        private static Vector2[] BuildDonutSegmentRing(Vector2 center, float innerR, float outerR, float centerDirRad, float halfAngleRad, int edges)
        {
            var ring = new Vector2[(2 * edges) + 2];
            var inc = (2f * halfAngleRad) / edges;
            var start = centerDirRad - halfAngleRad;
            var idxInner = (2 * edges) + 1;
            for (var i = 0; i <= edges; i++)
            {
                var (sin, cos) = MathF.SinCos(start + (i * inc));
                ring[i] = new Vector2(center.X + (outerR * sin), center.Y + (outerR * cos));
                ring[idxInner - i] = new Vector2(center.X + (innerR * sin), center.Y + (innerR * cos));
            }
            return ring;
        }

        private static Vector2[] BuildRectRing(Vector2 center, float halfW, float halfL) =>
        [
            new Vector2(center.X - halfW, center.Y - halfL),
            new Vector2(center.X + halfW, center.Y - halfL),
            new Vector2(center.X + halfW, center.Y + halfL),
            new Vector2(center.X - halfW, center.Y + halfL)
        ];

        public DRN1TrinitySeekerModule()
            : base(BmrArena)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Foray/DelubrumReginaeNormal/DRN1TrinitySeeker/DRN1.cs
            b.BaseArena(BmrArena);
            b.Oid(0x3131u, 10, isBoss: true);

            // Existing verified SimpleAOEs & hints
            b.SimpleAoe(23220u, HazardShape.Cone, 50f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23218u, HazardShape.Cross, 50f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23213u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23211u, HazardShape.Rect, 50f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23222u, statusId: 0u, severity: 3, hintCode: "raidwide");

            // MercyFourfoldAOE (50y 180-deg cone)
            b.SimpleAoe(23348u, HazardShape.Cone, 50f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // Tells & Mercy status
            b.Action(23214u, 100); // ScorchingShackle
            b.Action(23201u, 101); // BalefulBladeVisual1
            b.Action(23202u, 102); // BalefulBladeVisual2
            b.Action(23203u, 103); // IronSplitter
            b.Status(2056u, 110); // Mercy
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 50f, 0.262f, actionId: 23216u, iconId: 237u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new LineStackComponent(this, 0u, 23221u, lengthYalms: 50f, halfWidthYalms: 2.5f, durationSec: 5.9f, castActionId: 14588u));
            ActivatePersistentComponent(new TetherComponent(this, 128u, TetherMechanicKind.Chains, distanceYalms: 20f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 12f, 0.785f, actionId: 23223u, iconId: 243u, tetherId: 0u, isTankBuster: false));

            // MercifulMoon gaze & BalefulBlade knockbacks
            ActivatePersistentComponent(new Gaze(this, 23212u));
            ActivatePersistentComponent(new KnockbackComponent(this, 23336u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 23337u, 30f, isRadial: true, ignoreImmunity: true, isDrawIn: false));
        }
    }

    private sealed class DRN3QueensGuardModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private static readonly ArenaBoundsSpec BmrArena = ArenaBoundsSpec.CustomMultiDiff(new Vector2(244f, -162f), 29.5f, 0f, [ArenaCutout.Rect(new Vector2(244f, -132.145f), 20f, 1.25f), ArenaCutout.Rect(new Vector2(244f, -192.063f), 20f, 1.25f)]);

        public DRN3QueensGuardModule()
            : base(BmrArena)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Foray/DelubrumReginaeNormal/DRN3QueensGuard/DRN3.cs
            b.BaseArena(BmrArena);
            b.Oid(0x30BAu, 10, isBoss: true);

            // Existing verified SimpleAOEs & hints
            b.SimpleAoe(22534u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22515u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22514u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 22523u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 22537u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 22529u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 22545u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 22522u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 22536u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 22528u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 22544u, statusId: 0u, severity: 3, hintCode: "raidwide");

            // LotsCast bombs (10y circle)
            b.SimpleAoe(22525u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23402u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // TurretsTour (width 6 -> halfWidth 3)
            b.SimpleAoe(22541u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(22542u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(22543u, HazardShape.Rect, 50f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // CoatOfArms & Reversal tells
            b.Action(23187u, 100); // ReversalOfForcesExtra
            b.Action(22518u, 101); // CoatOfArmsFB
            b.Action(22519u, 102); // CoatOfArmsLR

            // Soft enrage raidwides
            b.CombatHint(CombatHintKind.Raidwide, actionId: 22521u, statusId: 0u, severity: 5, hintCode: "enrage_knight");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 22530u, statusId: 0u, severity: 5, hintCode: "enrage_warrior");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 22538u, statusId: 0u, severity: 5, hintCode: "enrage_soldier");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 22546u, statusId: 0u, severity: 5, hintCode: "enrage_gunner");
        }
    }

    private sealed class DRN5TrinityAvowedModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public DRN5TrinityAvowedModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-272f, -82f), 29.5f, 29.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Foray/DelubrumReginaeNormal/DRN5TrinityAvowed/DRN5.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-272f, -82f), 29.5f, 29.5f));
            b.Oid(0x30E6u, 10, isBoss: true);

            // Existing verified SimpleAOE & hint
            b.SimpleAoe(22900u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 22902u, statusId: 0u, severity: 3, hintCode: "raidwide");

            // Allegiant Arsenal stance changes & AoEs
            b.Action(22917u, 100); // AllegiantArsenalSword
            b.Action(22918u, 101); // AllegiantArsenalBow
            b.Action(22919u, 102); // AllegiantArsenalStaff
            b.SimpleAoe(22897u, HazardShape.Cone, 70f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22898u, HazardShape.Cone, 70f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22899u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);

            // FlamesOfBozja (45x50 rect -> halfWidth 25)
            b.SimpleAoe(22888u, HazardShape.Rect, 45f, 25f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // ShimmeringShot arrows (10x10 rect -> halfWidth 5)
            b.SimpleAoe(22889u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22890u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22891u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22892u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // ElementalImpact orbs (20y falloff) & blasts (22y circle)
            b.Action(22880u, 103); // ElementalImpactVisual1
            b.Action(22882u, 104); // ElementalImpactVisual2
            b.SimpleAoe(20377u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(20378u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(20309u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(20310u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(22884u, HazardShape.Circle, 22f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(22885u, HazardShape.Circle, 22f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(22886u, HazardShape.Circle, 22f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(22887u, HazardShape.Circle, 22f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);

            // BladeOfEntropy (40y 180-deg cones -> halfAngle 1.571)
            b.SimpleAoe(22893u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22894u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22895u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22896u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23397u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23398u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23399u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23400u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // Temperature statuses
            b.Status(2205u, 110); // RunningHot1
            b.Status(2212u, 111); // RunningHot2
            b.Status(2268u, 112); // RunningCold1
            b.Status(2274u, 113); // RunningCold2
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.785f, actionId: 22901u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        }
    }

    private sealed class DRN6QueenModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public DRN6QueenModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-272f, -415f), 29.5f, 29.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Foray/DelubrumReginaeNormal/DRN6Queen/DRN6.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-272f, -415f), 29.5f, 29.5f));
            b.Oid(0x310Bu, 10, isBoss: true);

            // Existing verified SimpleAOEs & hints
            b.SimpleAoe(22983u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23426u, HazardShape.Rect, 70f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23427u, HazardShape.Rect, 70f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22989u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22988u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22980u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23002u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 22981u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 22985u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 22984u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: 910u, severity: 4, hintCode: "cleanse");

            // Chess crosses (60x10 -> halfWidth 5)
            b.Action(22969u, 100); // QueensWill
            b.SimpleAoe(22970u, HazardShape.Cross, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22971u, HazardShape.Cross, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22972u, HazardShape.Cross, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22973u, HazardShape.Cross, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // LotsCast bombs (10y circle) & Reversal tell
            b.SimpleAoe(22994u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23430u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.Action(23360u, 101); // ReversalOfForcesExtra

            // TurretsTour (width 6 -> halfWidth 3)
            b.SimpleAoe(23008u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(23009u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(23010u, HazardShape.Rect, 50f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // Movement edicts & indicators
            b.Status(2056u, 110); // MovementIndicator
            b.Status(2474u, 111); // MovementEdict2
            b.Status(2475u, 112); // MovementEdict3
            b.Status(2476u, 113); // MovementEdict4
            b.Status(2480u, 114); // YourMove2Squares
            b.Status(2481u, 115); // YourMove3Squares
            b.Status(2482u, 116); // YourMove4Squares
        }
    }
}
