using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Delubrumreginaesavage;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 761 for duty 'delubrumreginaesavage' (Territory 937).
/// Backfilled across all 8 DRS bosses (Dahu, StygimolochWarrior, Phantom, StygimolochLord,
/// TrinitySeeker, QueensGuard, TrinityAvowed, Queen).
/// </summary>
public sealed class DelubrumreginaesavageEncounterScript : MultiBossEncounterScript
{
    public const string Key = "delubrumreginaesavage";
    public const uint MapTerritoryId = 937u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DelubrumreginaesavageEncounterScript()
    {
        RegisterBoss(new DRS3DahuModule(), [0x30A8u]);
        RegisterBoss(new DRS2StygimolochWarriorModule(), [0x30ABu]);
        RegisterBoss(new DRS5PhantomModule(), [0x30AEu]);
        RegisterBoss(new DRS7StygimolochLordModule(), [0x30B2u]);
        RegisterBoss(new DRS1TrinitySeekerModule(), [0x3135u]);
        RegisterBoss(new DRS4QueensGuardModule(), [0x30C3u]);
        RegisterBoss(new DRS6TrinityAvowedModule(), [0x30DCu]);
        RegisterBoss(new DRS8QueenModule(), [0x3114u]);
    }

    private sealed class DRS3DahuModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private static readonly ArenaBoundsSpec BmrArena = ArenaBoundsSpec.CustomMultiDiff(new Vector2(82f, 138f), 29.5f, 0f, [ArenaCutout.Rect(new Vector2(82f, 108.233f), 20f, 1.25f), ArenaCutout.Rect(new Vector2(82f, 167.738f), 20f, 1.25f)]);

        public DRS3DahuModule()
            : base(BmrArena)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Foray/DelubrumReginaeSavage/DRS3Dahu/DRS3.cs
            b.BaseArena(BmrArena);
            b.Oid(0x30A8u, 10, isBoss: true);

            // Existing verified SimpleAOEs
            b.SimpleAoe(22382u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22387u, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(22388u, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22376u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(22377u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // Left/Right Sided Shockwaves (20y 180-deg cones -> halfAngle 1.571)
            b.SimpleAoe(22383u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22384u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22385u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22386u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // Firebreathe rotating cone (60y 90-deg -> halfAngle 0.785)
            b.Action(22379u, 100); // FirebreatheRotating visual
            b.SimpleAoe(22380u, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.Icon(167u, 101); // FirebreatheCW
            b.Icon(168u, 102); // FirebreatheCCW

            // SpitFlame order icons (1..4)
            b.Icon(79u, 103);
            b.Icon(80u, 104);
            b.Icon(81u, 105);
            b.Icon(82u, 106);

            // Knockback visuals
            b.Action(22375u, 107); // FeralHowl visual
            b.Action(22392u, 108); // HystericAssault visual
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 30f, 0f, actionId: 21603u, iconId: 87u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 22391u, 4f));
            ActivatePersistentComponent(new KnockbackComponent(this, 23349u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 23363u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new Drs3SpitFlameComponent(this));
        }

        private sealed class Drs3SpitFlameComponent : EncounterComponent
        {
            private const uint IconBase = 79u;
            private readonly ulong[] _orderIds = new ulong[4];
            private int _nextIdx;
            private float _endSec;

            public Drs3SpitFlameComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_orderIds, 0, 4);
                _nextIdx = 0;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                for (uint i = 0; i < 4u; i++)
                    sink.RegisterOwnedHeadmarkerId(IconBase + i);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId is < IconBase or > (IconBase + 3u))
                    return;
                var resolved = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                if (resolved == 0UL)
                    return;
                _orderIds[iconId - IconBase] = resolved;
                if (_endSec <= nowSec)
                    _nextIdx = 0;
                _endSec = nowSec + 14.0f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 22391u && _endSec > nowSec && _nextIdx < 4)
                    _nextIdx++;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_endSec > 0f && (world.NowSec > _endSec || _nextIdx >= 4))
                {
                    Array.Clear(_orderIds, 0, 4);
                    _nextIdx = 0;
                    _endSec = 0f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var now = world.NowSec;
                if (_endSec <= now)
                    return;
                for (var i = _nextIdx; i < 4; i++)
                {
                    var id = _orderIds[i];
                    if (id == 0UL || id == world.Player.EntityId || !world.TryFindActor(id, out var target) || !target.IsAlive)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(target.PosXZ, 4.5f, now, MathF.Min(_endSec, now + 3.0f),
                        HazardCertainty.AllyOwnedDynamic, target.EntityId, IconBase + (uint)i, dangerWeight: i == _nextIdx ? 2.5f : 1.5f, actionId: 22391u));
                }
            }
        }
    }

    private sealed class DRS2StygimolochWarriorModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public DRS2StygimolochWarriorModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-160f, 78f), 17.5f, 17.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Foray/DelubrumReginaeSavage/DRS2StygimolochWarrior/DRS2.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-160f, 78f), 17.5f, 17.5f));
            b.Oid(0x30ABu, 10, isBoss: true);

            // Existing verified SimpleAOEs
            b.SimpleAoe(22409u, HazardShape.Cone, 6f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22399u, HazardShape.Rect, 44f, 24f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22423u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22415u, HazardShape.Rect, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22418u, HazardShape.Rect, 44f, 24f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22417u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // FlailingStrike cones (40y 60-deg -> halfAngle 0.524)
            b.SimpleAoe(22412u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22413u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // Entrapment / trap-check tells
            b.Action(22397u, 100); // Entrapment
            b.Action(22401u, 101); // SurgingFlames
            b.Action(22403u, 102); // SurgingFlood
            b.Action(22405u, 103); // WitheringCurse
            b.Action(22425u, 104); // UnrelentingCharge
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 22424u, 13f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 22398u, 60f, isRadial: true, ignoreImmunity: false, isDrawIn: true));
            ActivatePersistentComponent(new KnockbackComponent(this, 22426u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 40f, 0.524f, actionId: 0u, iconId: 0u, tetherId: 17u, isTankBuster: false));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 22411u, 5f));
            ActivatePersistentComponent(new ForcedMarchComponent(this, 1293u, backwardStatusId: 1294u, leftStatusId: 1295u, rightStatusId: 1296u, marchDistanceYalms: 4f));
        }
    }

    private sealed class DRS5PhantomModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public DRS5PhantomModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(202f, -374f), 23.5f, 29.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Foray/DelubrumReginaeSavage/DRS5Phantom/DRS5.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(202f, -374f), 23.5f, 29.5f));
            b.Oid(0x30AEu, 10, isBoss: true);

            // Malediction of Agony raidwide
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23350u, statusId: 0u, severity: 3, hintCode: "malediction_of_agony");

            // Miasma AoEs (Creeping rect 50x12, Lingering circle 8, Swirling donut 5-19)
            b.SimpleAoe(22452u, HazardShape.Rect, 50f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22453u, HazardShape.Rect, 50f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22454u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22455u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22456u, HazardShape.Donut, 19f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22457u, HazardShape.Donut, 19f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x30B1u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x30B0u], priority: 10));
        }
    }

    private sealed class DRS7StygimolochLordModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public DRS7StygimolochLordModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-416f, -184f), 34.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Foray/DelubrumReginaeSavage/DRS7StygimolochLord/DRS7.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-416f, -184f), 34.5f));
            b.Oid(0x30B2u, 10, isBoss: true);
            b.Oid(0x30B3u, 10, isBoss: true);

            // Existing verified SimpleAOEs
            b.SimpleAoe(22487u, HazardShape.Cone, 9f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22488u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22481u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22470u, HazardShape.Donut, 17f, 12f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22469u, HazardShape.Donut, 30f, 25f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22476u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // ViciousSwipe (8y circle + KB), CrushingHoof proximity (25y circle), raidwide
            b.SimpleAoe(21842u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(22486u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23352u, statusId: 0u, severity: 3, hintCode: "thunderous_discharge");
            b.Action(22485u, 100); // CrushingHoof visual
            b.Action(22467u, 101); // MemoryOfTheLabyrinth

            // RapidBolts icon & FatefulWords debuffs
            b.Icon(160u, 110);
            b.Status(2430u, 120); // WanderersFate (knockback)
            b.Status(2431u, 121); // SacrificesFate (attract)
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 21842u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 22474u, 6f, isRadial: true, ignoreImmunity: true, isDrawIn: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 0u, dropActionId: 22478u, dropDurationSec: 20f));
        }
    }

    private sealed class DRS1TrinitySeekerModule : EcsEncounterModule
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

        public DRS1TrinitySeekerModule()
            : base(BmrArena)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Foray/DelubrumReginaeSavage/DRS1TrinitySeeker/DRS1.cs
            b.BaseArena(BmrArena);
            b.Oid(0x3135u, 10, isBoss: true);

            // Existing verified SimpleAOEs
            b.SimpleAoe(23242u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23240u, HazardShape.Rect, 50f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23257u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // VerdantTempest raidwides
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23251u, statusId: 0u, severity: 3, hintCode: "verdant_tempest");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23347u, statusId: 0u, severity: 3, hintCode: "verdant_tempest_aoe");

            // ActOfMercy (50x8 cross -> halfWidth 4), MercyFourfoldAOE (50y 180-deg cone)
            b.SimpleAoe(23247u, HazardShape.Cross, 50f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23444u, HazardShape.Cone, 50f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // BalefulComet (12y circle) & BalefulFirestorm (50x20 rect -> halfWidth 10)
            b.SimpleAoe(23255u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(23256u, HazardShape.Rect, 50f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // Tells & Mercy status
            b.Action(23248u, 100); // BalefulSwathe
            b.Action(23243u, 101); // ScorchingShackle
            b.Action(23232u, 102); // IronSplitter
            b.Status(2056u, 110); // Mercy
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new TetherComponent(this, 128u, TetherMechanicKind.Chains, distanceYalms: 20f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 12f, 0.785f, actionId: 23252u, iconId: 243u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 50f, 0.262f, actionId: 23245u, iconId: 237u, tetherId: 0u, isTankBuster: false));

            // MercifulMoon gaze & BalefulBlade knockbacks
            ActivatePersistentComponent(new Gaze(this, 23241u));
            ActivatePersistentComponent(new KnockbackComponent(this, 23230u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 23231u, 30f, isRadial: true, ignoreImmunity: true, isDrawIn: false));

            // BalefulOnslaught tankbusters & IronImpact line stack
            ActivatePersistentComponent(new SharedTankbusterComponent(this, 10f, actionId: 23253u, iconId: 0u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 10f, 0.785f, actionId: 23254u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new LineStackComponent(this, 0u, 23250u, lengthYalms: 50f, halfWidthYalms: 4f, durationSec: 5f, castActionId: 23250u, minStackSize: 4, groupingMode: PartyGroupingMode.LightParty));
            ActivatePersistentComponent(new Drs1ScorchingShackleComponent(this));
        }

        private sealed class Drs1ScorchingShackleComponent : EncounterComponent
        {
            private float _shackleEndSec;
            public Drs1ScorchingShackleComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _shackleEndSec = 0f;

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 23243u)
                    _shackleEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_shackleEndSec <= world.NowSec)
                    return;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = 23243u,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _shackleEndSec,
                    Severity = 3,
                    HintCode = "drs1_scorching_shackle"
                });
            }
        }
    }

    private sealed class DRS4QueensGuardModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private static readonly ArenaBoundsSpec BmrArena = ArenaBoundsSpec.CustomMultiDiff(new Vector2(244f, -162f), 29.5f, 0f, [ArenaCutout.Rect(new Vector2(244f, -132.145f), 20f, 1.25f), ArenaCutout.Rect(new Vector2(244f, -192.063f), 20f, 1.25f)]);

        public DRS4QueensGuardModule()
            : base(BmrArena)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Foray/DelubrumReginaeSavage/DRS4QueensGuard/DRS4.cs
            b.BaseArena(BmrArena);
            b.Oid(0x30C3u, 10, isBoss: true);

            // Existing verified SimpleAOEs
            b.SimpleAoe(22554u, HazardShape.Rect, 20f, 2.5f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(22553u, HazardShape.Rect, 20f, 2.5f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(22552u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22551u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22550u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22585u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // UnluckyLot sphere (20y circle), LotsCast bombs (10y circle)
            b.Action(22556u, 100); // OptimalOffensiveShieldMoveSphere
            b.SimpleAoe(22557u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(23405u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22568u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23479u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // WindsOfWeight (20y circles) & GreatBallOfFire (10y/18y circles)
            b.SimpleAoe(22571u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(22572u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(22589u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(22590u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);

            // TurretsTour (unseen & normal)
            b.Action(22604u, 101); // QueensShotUnseen
            b.SimpleAoe(22606u, HazardShape.Rect, 50f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.Action(22598u, 102); // TurretsTourNormal
            b.SimpleAoe(22599u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(22600u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(22601u, HazardShape.Rect, 55f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // Portents, CoatOfArms, Fracture
            b.Action(22591u, 103); // FieryPortent
            b.Action(22592u, 104); // IcyPortent
            b.Action(22559u, 105); // CoatOfArmsFB
            b.Action(22560u, 106); // CoatOfArmsLR
            b.SimpleAoe(23445u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);

            // Statuses
            b.Status(812u, 110); // MagicVulnerabilityDown
            b.Status(899u, 111); // PhysicalVulnerabilityDown
            b.Status(1707u, 112); // RightUnseen
            b.Status(1708u, 113); // LeftUnseen
            b.Status(1709u, 114); // BackUnseen
            b.Status(2426u, 115); // AboveBoardPlayerLong
            b.Status(2427u, 116); // AboveBoardPlayerShort
            b.Status(2428u, 117); // AboveBoardBombLong
            b.Status(2429u, 118); // AboveBoardBombShort
            b.Status(2447u, 119); // ReversalOfForces
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 22555u, 10f, isRadial: true, ignoreImmunity: true, isDrawIn: false));
            ActivatePersistentComponent(new TetherComponent(this, 136u, TetherMechanicKind.InterceptTether, distanceYalms: 20f));
            ActivatePersistentComponent(new TetherComponent(this, 137u, TetherMechanicKind.InterceptTether, distanceYalms: 20f));
            ActivatePersistentComponent(new DrsAboveBoardStatusComponent(this));
        }
    }

    private sealed class DRS6TrinityAvowedModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public DRS6TrinityAvowedModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-272f, -82f), 29.5f, 29.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Foray/DelubrumReginaeSavage/DRS6TrinityAvowed/DRS6.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-272f, -82f), 29.5f, 29.5f));
            b.Oid(0x30DCu, 10, isBoss: true);

            // Existing verified SimpleAOE
            b.SimpleAoe(22861u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // GloryOfBozja raidwide
            b.CombatHint(CombatHintKind.Raidwide, actionId: 22863u, statusId: 0u, severity: 3, hintCode: "glory_of_bozja");

            // Allegiant Arsenal stance changes & AoEs
            b.Action(22917u, 100); // AllegiantArsenalSword
            b.Action(22918u, 101); // AllegiantArsenalBow
            b.Action(22919u, 102); // AllegiantArsenalStaff
            b.SimpleAoe(22858u, HazardShape.Cone, 70f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22859u, HazardShape.Cone, 70f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22860u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);

            // Elemental Impact proximity orbs (20y falloff)
            b.Action(22825u, 103); // ElementalImpact1
            b.Action(22827u, 104); // ElementalImpact2
            b.SimpleAoe(20308u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(20060u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(20307u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(20306u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SharedTankbusterComponent(this, 5f, actionId: 23477u, iconId: 0u));
            ActivatePersistentComponent(new SharedTankbusterComponent(this, 5f, actionId: 22862u, iconId: 0u));
            ActivatePersistentComponent(new Drs6ElementalImpactComponent(this));
        }

        private sealed class Drs6ElementalImpactComponent : EncounterComponent
        {
            private readonly Vector2[] _impactPos = new Vector2[4];
            private readonly float[] _impactEnd = new float[4];
            private int _count;

            public Drs6ElementalImpactComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (22825u or 22827u))
                    return;
                if (_count < _impactPos.Length)
                {
                    _impactPos[_count] = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _impactEnd[_count] = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
                    _count++;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                var now = world.NowSec;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (now > _impactEnd[i] + 0.3f)
                    {
                        _count--;
                        _impactPos[i] = _impactPos[_count];
                        _impactEnd[i] = _impactEnd[_count];
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var now = world.NowSec;
                for (var i = 0; i < _count; i++)
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x592900u + (uint)i,
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = _impactPos[i],
                        RadiusYalms = 6f,
                        Label = "TEMP-ORB",
                        ExpiresAtSec = _impactEnd[i]
                    });
                }
            }
        }
    }

    private sealed class DRS8QueenModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public DRS8QueenModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-272f, -415f), 29.5f, 29.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Foray/DelubrumReginaeSavage/DRS8Queen/DRS8.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-272f, -415f), 29.5f, 29.5f));
            b.Oid(0x3114u, 10, isBoss: true);

            // Existing verified SimpleAOEs
            b.SimpleAoe(23028u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23043u, HazardShape.Rect, 20f, 2.5f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(23428u, HazardShape.Rect, 70f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23429u, HazardShape.Rect, 70f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23069u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23041u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23040u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23039u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23031u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // Raidwides & tankbuster
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23415u, statusId: 0u, severity: 3, hintCode: "empyrean_iniquity");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 21487u, statusId: 0u, severity: 4, hintCode: "gods_save_the_queen");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 21486u, statusId: 0u, severity: 4, hintCode: "maelstroms_bolt");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 23480u, statusId: 0u, severity: 4, hintCode: "cleansing_slash_2");

            // UnluckyLot sphere, WindsOfWeight, TurretsTour, LotsCast
            b.Action(23045u, 100); // OptimalOffensiveMoveSphere
            b.SimpleAoe(23046u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(23056u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(23057u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.Action(23085u, 101); // QueensShot
            b.SimpleAoe(23087u, HazardShape.Rect, 50f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23080u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(23081u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(23082u, HazardShape.Rect, 50f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.Action(23073u, 102); // FieryPortent
            b.Action(23074u, 103); // IcyPortent
            b.SimpleAoe(23053u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23433u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23478u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // Statuses
            b.Status(149u, 110); // Stun
            b.Status(1707u, 111); // RightUnseen
            b.Status(1708u, 112); // LeftUnseen
            b.Status(1709u, 113); // BackUnseen
            b.Status(2426u, 114); // AboveBoardPlayerLong
            b.Status(2427u, 115); // AboveBoardPlayerShort
            b.Status(2428u, 116); // AboveBoardBombLong
            b.Status(2429u, 117); // AboveBoardBombShort
            b.Status(2447u, 118); // ReversalOfForces
            b.Status(2474u, 119); // MovementEdictShort2
            b.Status(2475u, 120); // MovementEdictShort3
            b.Status(2476u, 121); // MovementEdictShort4
            b.Status(2477u, 122); // MovementEdictLong2
            b.Status(2478u, 123); // MovementEdictLong3
            b.Status(2479u, 124); // MovementEdictLong4
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 23044u, 10f, isRadial: true, ignoreImmunity: true, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 23031u, 15f, isRadial: false, ignoreImmunity: false, isDrawIn: false, isSplitLeftRight: true));
            ActivatePersistentComponent(new DrsAboveBoardStatusComponent(this));
        }
    }

    private sealed class DrsAboveBoardStatusComponent : EncounterComponent
    {
        private bool _playerLong;
        private bool _playerShort;
        private bool _reversed;
        private float _aboveEndSec;
        private int _edictSteps;
        private float _edictEndSec;

        public DrsAboveBoardStatusComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _playerLong = false;
            _playerShort = false;
            _reversed = false;
            _aboveEndSec = 0f;
            _edictSteps = 0;
            _edictEndSec = 0f;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (!actor.IsPlayer)
                return;
            var endSec = nowSec + MathF.Max(1.0f, status.RemainingSec);
            switch (status.StatusId)
            {
                case 2426u: _playerLong = true; _aboveEndSec = endSec; break;
                case 2427u: _playerShort = true; _aboveEndSec = endSec; break;
                case 2447u: _reversed = true; _aboveEndSec = MathF.Max(_aboveEndSec, endSec); break;
                case 2474u:
                case 2477u:
                    _edictSteps = 2; _edictEndSec = endSec; break;
                case 2475u:
                case 2478u:
                    _edictSteps = 3; _edictEndSec = endSec; break;
                case 2476u:
                case 2479u:
                    _edictSteps = 4; _edictEndSec = endSec; break;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (!actor.IsPlayer)
                return;
            switch (status.StatusId)
            {
                case 2426u: _playerLong = false; break;
                case 2427u: _playerShort = false; break;
                case 2447u: _reversed = false; break;
                case 2474u:
                case 2475u:
                case 2476u:
                case 2477u:
                case 2478u:
                case 2479u:
                    _edictSteps = 0;
                    _edictEndSec = 0f;
                    break;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if ((_playerLong || _playerShort) && _aboveEndSec > now)
            {
                var effectiveLong = _reversed ? !_playerLong : _playerLong;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = effectiveLong ? 2426u : 2427u,
                    TargetPartyMask = (uint)world.PlayerSlot < 8u ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    TriggerAtSec = _aboveEndSec,
                    Severity = 3,
                    HintCode = effectiveLong ? "drs_above_board_long" : "drs_above_board_short"
                });
            }
            if (_edictSteps > 0 && _edictEndSec > now)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = 2474u,
                    TargetPartyMask = (uint)world.PlayerSlot < 8u ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    TriggerAtSec = _edictEndSec,
                    Severity = 3,
                    HintCode = _edictSteps switch { 2 => "drs_edict_2", 3 => "drs_edict_3", _ => "drs_edict_4" }
                });
            }
        }
    }
}
