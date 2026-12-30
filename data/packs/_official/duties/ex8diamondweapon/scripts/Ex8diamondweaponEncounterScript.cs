using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex8diamondweapon;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 782 for duty 'ex8diamondweapon' (Territory 951).
/// Backfilled with full Ex8DiamondWeapon mechanics (AdamantPurge, ClawSwipe, HomingLaser, AetherialBullet,
/// AuriCyclone, AuriArtsZigZag, DiamondShrapnel, AdamantSphere, FloodRay, CodeChiXiStigma).
/// </summary>
public sealed class Ex8diamondweaponEncounterScript : EcsEncounterModule
{
    public const string Key = "ex8diamondweapon";
    public const uint MapTerritoryId = 951u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    private static readonly ArenaBoundsSpec LeftDeck = ArenaBoundsSpec.Rect(new Vector2(80f, 100f), 10f, 20f);
    private static readonly ArenaBoundsSpec RightDeck = ArenaBoundsSpec.Rect(new Vector2(120f, 100f), 10f, 20f);
    private static readonly ArenaBoundsSpec BothShips = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create(
    [
        [new Vector2(70f, 80f), new Vector2(90f, 80f), new Vector2(90f, 120f), new Vector2(70f, 120f)],
        [new Vector2(110f, 80f), new Vector2(130f, 80f), new Vector2(130f, 120f), new Vector2(110f, 120f)]
    ]));

    public Ex8diamondweaponEncounterScript()
        : base(BothShips)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Extreme/Ex8DiamondWeapon/Ex8DiamondWeapon.cs
        // 2-deck arena (BothShips): LeftDeck (80,100) 10x20, RightDeck (120,100) 10x20
        b.BaseArena(BothShips);
        b.Oid(0x32DFu, 10, isBoss: true);

        // Existing verified SimpleAOEs and hints
        b.SimpleAoe(24526u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(24527u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(24531u, HazardShape.Rect, 42f, 11f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 24508u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 24487u, statusId: 0u, severity: 3, hintCode: "raidwide");

        // ClawSwipe rects (22x42 -> halfWidth 21)
        b.SimpleAoe(24514u, HazardShape.Rect, 22f, 21f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(24515u, HazardShape.Rect, 22f, 21f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // AetherialBullet rects (40x5 -> halfWidth 2.5)
        b.SimpleAoe(24491u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // AuriArts dash charges (width 10 -> halfWidth 5)
        b.SimpleAoe(24921u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(24525u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: true);

        // AdamantSphere tower bursts (3y circle) & fail (100y circle)
        b.SimpleAoe(24518u, HazardShape.Circle, 100f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);

        // DiamondRain hit & FloodRay visual/enrage tells
        b.CombatHint(CombatHintKind.Raidwide, actionId: 24521u, statusId: 0u, severity: 3, hintCode: "diamond_rain");
        b.Action(24493u, 100); // CodeChiXiStigma
        b.Action(24486u, 101); // FloodRayVisual
        b.Action(24557u, 102); // FloodRayEnrageVisual
        b.Action(24558u, 103); // FloodRayEnrage
        b.Action(24900u, 104); // AdamantSphere
        b.Action(24489u, 105); // ArticulatedBits
        b.Action(24513u, 106); // ArticulatedBits2
        b.Action(24490u, 107); // FistVisual
        b.Action(24494u, 108); // RestoringArmor
        b.Action(24495u, 109); // AuriArtsZigZag2
        b.Action(24568u, 110); // AuriArtsZigZag
        b.Action(24498u, 111); // AuriArtsHang
        b.Action(24501u, 112); // AuriArtsSlam

        // FloodRay order headmarkers (icons 79..86)
        b.Icon(79u, 110);
        b.Icon(86u, 111);

        // SystemLock status (teleporter lockout, SID 2578)
        b.Status(2578u, 120);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Existing verified components
        ActivatePersistentComponent(new TeleportersComponent(this));
        ActivatePersistentComponent(new KnockbackComponent(this, 24528u, 18f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 20f, 0f, actionId: 24522u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 24509u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new LineStackComponent(this, 243u, 24481u, lengthYalms: 40f, halfWidthYalms: 3f, durationSec: 5.1f, castActionId: 0u));

        // HomingLaser spread (5y circle, AID 24516)
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 24516u, 5f));

        // AdamantPurge platform claw telegraphs (22x42 -> halfWidth 21)
        ActivatePersistentComponent(new AdamantPurgeComponent(this));

        // AuriCyclone platform knockbacks (24529/24530, 25y radial)
        ActivatePersistentComponent(new KnockbackComponent(this, 24529u, 25f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 24530u, 25f, isRadial: true, ignoreImmunity: false, isDrawIn: false));

        // Fist platform tethers (57 same platform, 1 other platform)
        ActivatePersistentComponent(new TetherComponent(this, 57u, TetherMechanicKind.StretchTether, distanceYalms: 20f, durationSec: 8f));
        ActivatePersistentComponent(new TetherComponent(this, 1u, TetherMechanicKind.StretchTether, distanceYalms: 20f, durationSec: 8f));

        // DiamondShrapnel chasing AoE (8y circle, 1s interval, 5 hits, icon 197)
        ActivatePersistentComponent(new ChasingAoeComponent(this, 24523u, 24524u, 8f, intervalSec: 1f, numHits: 5, iconId: 197u));

        // AdamantSphere towers (3y circle, 1-man soak)
        ActivatePersistentComponent(new TowerComponent(this, 24517u, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 1));

        // FloodRay sequential cone bait (40y, 45-deg half-angle = 0.785 rad)
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 40f, 0.785f, actionId: 24519u, iconId: 0u, tetherId: 0u, isTankBuster: false));
    }

    private sealed class AdamantPurgeComponent : EncounterComponent
    {
        private bool _active;
        private bool _rightSide;
        private float _startSec;
        private float _endSec;

        public AdamantPurgeComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(24474u);
            sink.RegisterOwnedActionId(24475u);
            sink.RegisterOwnedActionId(24476u);
            sink.RegisterOwnedActionId(24477u);
            sink.RegisterOwnedActionId(24482u);
            sink.RegisterOwnedActionId(24483u);
            sink.RegisterOwnedActionId(24484u);
            sink.RegisterOwnedActionId(24485u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is not (24474u or 24475u or 24476u or 24477u or 24482u or 24483u or 24484u or 24485u))
                return;
            _active = true;
            _rightSide = (id & 1u) == 0u;
            _endSec = cast.EndSec > nowSec ? cast.EndSec + 10.9f : nowSec + 14.9f;
            _startSec = MathF.Max(nowSec, _endSec - 0.35f);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 24514u or 24515u)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 1.0f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            var origin = new Vector2(_rightSide ? 109f : 91f, 100f);
            var facing = _rightSide ? MathF.PI * 0.5f : -MathF.PI * 0.5f;
            var startSec = MathF.Max(world.NowSec, _endSec - 0.35f);
            sink.SubmitHazard(HazardSpec.Rect(origin, facing, 22f, 21f, startSec, _endSec, id: _rightSide ? 24474u : 24475u, actionId: _rightSide ? 24474u : 24475u));
        }
    }

    private sealed class TeleportersComponent : EncounterComponent
    {
        private static readonly Vector2[] PadPositions =
        [
            new Vector2(111.5f, 110f),
            new Vector2(111.5f, 90f),
            new Vector2(88.5f, 110f),
            new Vector2(88.5f, 90f)
        ];

        private static readonly Vector2[] PadLandings =
        [
            new Vector2(88.5f, 110f),
            new Vector2(88.5f, 90f),
            new Vector2(111.5f, 110f),
            new Vector2(111.5f, 90f)
        ];

        private readonly bool[] _enabled = new bool[4];

        public TeleportersComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_enabled, 0, _enabled.Length);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index is < 0x03 or > 0x06)
                return;
            if (mapEffect.State == 0x00020001u)
                _enabled[mapEffect.Index - 3] = true;
            else if (mapEffect.State == 0x00080004u)
                _enabled[mapEffect.Index - 3] = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var elevY = world.Player.PositionYalms.Y;
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 0, Bounds = LeftDeck, ElevationY = elevY, IsWalkableNow = true });
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 1, Bounds = RightDeck, ElevationY = elevY, IsWalkableNow = true });

            for (var i = 0; i < 4; i++)
            {
                if (!_enabled[i])
                    continue;
                var fromRight = i < 2;
                sink.SubmitAffordance(new AffordanceSpec
                {
                    Id = 2400u + (uint)i,
                    TriggerKind = AffordanceTriggerKind.WalkInZone,
                    LaunchMode = AffordanceLaunchMode.FixedLanding,
                    FromIslandId = (byte)(fromRight ? 1 : 0),
                    ToIslandId = (byte)(fromRight ? 0 : 1),
                    TriggerXZ = PadPositions[i],
                    TriggerRadiusYalms = 1f,
                    LandingXZ = PadLandings[i],
                    IsPortal = true
                });
            }
        }
    }
}
