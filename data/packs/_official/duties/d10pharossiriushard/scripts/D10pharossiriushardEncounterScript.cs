using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D10pharossiriushard;

/// <summary>
/// Encounter script for duty 'd10pharossiriushard' (Pharos Sirius (Hard), Territory 510, CFC 40).
/// Verified against CN Lumina (T510, 5300..5340), planmap.lgb LVD_MapRange_01, and 3 live FFLogs v2
/// difficulty=10 clears (bh3xYnTPZGLawVd1#1, kwHfngbRCp6rTAjD#4, mpt2YyhkF7badMnR#7).
/// Strictly isolated from normal Pharos Sirius 'd17pharossirius' (T160).
/// </summary>
public sealed class D10pharossiriushardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d10pharossiriushard";
    public const uint MapTerritoryId = 510u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D10pharossiriushardEncounterScript()
    {
        RegisterBoss(new D101GhrahLuminaryModule(), [0x143Cu]);
        RegisterBoss(new D102BeGuModule(), [0x1441u]);
        RegisterBoss(new D103ProgenitrixModule(), [0x1447u]);
    }

    private sealed class D101GhrahLuminaryModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D101GhrahLuminaryModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21.32f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_MapRange_01 5964413 (-0.25,-4.33) and FFLogs boss X=[-5,13.9], Z=[3.3,13.5].
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21.32f));
            b.Oid(0x143Cu, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina verified durations and origins (ta=false -> SourceActor except 5309u).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 5310u, HazardShape.Rect, 7f, 2f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 5309u, HazardShape.Circle, 6f, 0f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 5312u, HazardShape.Cone, 7f, 1.047f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));

            ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: 2006551u, dropActionId: 0u));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x143Du, 0x143Eu], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x143Bu], priority: 10));
            // Scope Deadly Thrust cleave (5307u) to boss OID 0x143Cu so adds cannot emit bogus cones.
            ActivatePersistentComponent(new CleaveComponent(
                this, 5307u, HazardShape.Cone, 8.3f, 1.047f,
                activeOnlyDuringCast: false, enemyOids: [0x143Cu], originAtTarget: false));
            ActivatePersistentComponent(new CorruptSlimePreyOwnershipComponent(this));
        }
    }

    /// <summary>
    /// Owns FFLogs-verified Corrupt Slime (5178) passable prey marker 61u, tether 45u, and cast 5305u
    /// to prevent bogus generic 5y avoidance circles/tether walls while players pass prey to adds.
    /// </summary>
    private sealed class CorruptSlimePreyOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(61u);
            sink.RegisterOwnedTetherId(45u);
            sink.RegisterOwnedActionId(5305u);
        }
    }

    private sealed class D102BeGuModule : EcsEncounterModule
    {
        private static readonly Vector2[] Polygon =
        [
            new(42f, -35.9f), new(48.9f, -37.1f), new(52.1f, -38.6f), new(55f, -40.6f),
            new(57.4f, -43f), new(59.5f, -45.9f), new(61f, -49.1f), new(61.8f, -52.5f),
            new(61.5f, -61.2f), new(59.5f, -66.1f), new(57.5f, -69f), new(55f, -71.5f),
            new(50.5f, -74.3f), new(47.2f, -75.5f), new(42f, -76.2f), new(38.5f, -75.9f),
            new(33.5f, -74.3f), new(29f, -71.4f), new(26.6f, -69f), new(24.6f, -66.1f),
            new(22.4f, -61.3f), new(22.3f, -52.5f), new(22.4f, -50.7f), new(24.6f, -46f),
            new(26.6f, -43.1f), new(29.1f, -40.6f), new(35.1f, -37.1f)
        ];

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D102BeGuModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([Polygon])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_MapRange_01 5964393 cylinder (43.01,-56) r=22.5 and FFLogs X=[38.7,58.4].
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([Polygon])));
            b.Oid(0x1441u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5318u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina verified durations and origins (5317u proximity 5.0f fixed from default 4.0f).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 5314u, HazardShape.Circle, 3f, 0f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 5320u, HazardShape.Circle, 7.5f, 0f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 5317u, HazardShape.Circle, 15f, 0f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));

            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1443u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1444u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1445u], priority: 10));
            // Scope Excavate cleave (5319u) to boss OID 0x1441u so adds cannot emit bogus rects.
            ActivatePersistentComponent(new CleaveComponent(
                this, 5319u, HazardShape.Rect, 6.5f, 2f,
                activeOnlyDuringCast: false, enemyOids: [0x1441u], originAtTarget: false));
            ActivatePersistentComponent(new BeGuTetherOwnershipComponent(this));
        }
    }

    /// <summary>
    /// Owns FFLogs-verified Boss 2 tethers 17u (Spoiled Slime 5189 -> Player) and 6u (Alchemical Engine 5187 -> Boss 5185)
    /// to prevent bogus generic 2y tether capsule walls.
    /// </summary>
    private sealed class BeGuTetherOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(17u);
            sink.RegisterOwnedTetherId(6u);
        }
    }

    private sealed class D103ProgenitrixModule : EcsEncounterModule
    {
        private static readonly Vector2[] Polygon =
        [
            new(-95.4f, -272.3f), new(-89.8f, -272.2f), new(-88f, -272.7f), new(-84.7f, -274.4f),
            new(-81.7f, -276.7f), new(-79.3f, -279.5f), new(-77.4f, -282.6f), new(-76.1f, -286f),
            new(-75.4f, -291.3f), new(-76.7f, -298f), new(-78f, -301.1f), new(-81f, -305.1f),
            new(-83.4f, -307.2f), new(-87.6f, -309.7f), new(-90.7f, -310.7f), new(-95.4f, -311.3f),
            new(-100.1f, -310.7f), new(-103.2f, -309.7f), new(-107.4f, -307.3f), new(-109.8f, -305.1f),
            new(-112.8f, -301.1f), new(-114.2f, -298f), new(-115.4f, -291.2f), new(-114.7f, -286f),
            new(-113.4f, -282.6f), new(-111.5f, -279.5f), new(-109.1f, -276.7f), new(-106.1f, -274.4f),
            new(-102.8f, -272.7f)
        ];

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D103ProgenitrixModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([Polygon])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_MapRange_01 5964455 (-93.21,-297.21) and FFLogs X=[-98.2,-95.5], Z=[-292.6,-291.2].
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([Polygon])));
            b.Oid(0x1447u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5329u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5326u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5331u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina verified durations and origins (5323u 5.0f fixed from default 4.0f).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 5327u, HazardShape.Circle, 6.9f, 0f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 5323u, HazardShape.Circle, 8f, 0f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));

            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x144Au, 0x14C9u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x144Bu], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x144Cu], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(
                this, 5322u, HazardShape.Cone, 11.75f, 1.047f,
                activeOnlyDuringCast: false, enemyOids: [0x1447u, 0x1448u], originAtTarget: false));
        }
    }
}
