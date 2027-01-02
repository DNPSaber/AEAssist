using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T04zelenia;

/// <summary>
/// Recollection (Normal) / T04Zelenia (t04zelenia, Territory 1270, CFC 1030).
/// Covers Lumina and combat-log-v1 verified normal-mode mechanics:
/// Single-ring 6-sector Roseblood floor conduction (MapEffect 0x04..0x09 + center 4y hole 0x01 + magic orb 43443),
/// Alexandrian Thunder III (43101/43102/43439/43440/43441) &amp; Thunder IV (43084/43085),
/// Thunder Slash staggered 6-wave cones (43082/43083), Explosion towers (Omen 638/639/640),
/// Shock puddles (HM 581 + 43058-43063), Stock Break stack (HM 590 + 43086-43090),
/// Holy Hazard, Specter of the Lost (HM 471), Knockback, and Raidwide/Enrage hints.
/// Unverified Extreme (ex72) IDs are intentionally omitted.
/// </summary>
public sealed class T04zeleniaEncounterScript : EcsEncounterModule
{
    public const string Key = "t04zelenia";
    public const uint MapTerritoryId = 1270u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaRadiusYalms = 16f;
    private const float RoseInnerRadiusYalms = 4f;
    private const float RoseTileSampleRadiusYalms = 13.5f;
    private const ushort ModIdCenterHole = 20;
    private const short ModPrioCenterHole = 10;

    // Primary boss actor OID (verified against metadata.json primaryActorOid=18371).
    public const uint OidBoss = 0x47C3u;
    public const uint OidMagicOrb = 0x485Bu;
    public const uint TetherMagicOrb = 197u;

    // Verified normal-mode Action IDs (Lumina cn sqpack + combat-log-v1).
    public const uint AidShockVisual = 43056u;
    public const uint AidShockLock = 43057u;
    public const uint AidShock1 = 43058u;
    public const uint AidShock2 = 43059u;
    public const uint AidShock3 = 43060u;
    public const uint AidShock4 = 43061u;
    public const uint AidShock5 = 43062u;
    public const uint AidShock6 = 43063u;

    public const uint AidExplosionShort2 = 43066u;     // Omen 639: hori_2trap_o1v (6s, ER=3)
    public const uint AidExplosionShort3 = 43068u;     // Omen 640: hori_3trap_o1v (6s, ER=3)
    public const uint AidValorousAscension = 43071u;   // Raidwide 1 (3.7s, ER=50)
    public const uint AidValorousAscension2 = 43072u;  // Raidwide 2
    public const uint AidValorousAscension3 = 43073u;  // Raidwide 3
    public const uint AidThunderSlashA = 43082u;       // Omen 3: gl_fan060_1bf (6.7s, ER=24)
    public const uint AidThunderSlashB = 43083u;       // Omen 3: gl_fan060_1bf (6.7s, ER=24)
    public const uint AidThunderIVCircle = 43084u;     // CastType 6, no Omen (6.7s, ER=8)
    public const uint AidThunderIVDonut = 43085u;      // CastType 6, no Omen (6.7s, ER=24)
    public const uint AidStockBreakVisual = 43086u;    // 7s multi-hit stack telegraph
    public const uint AidStockBreak1 = 43087u;         // Stack hit 1
    public const uint AidStockBreak2 = 43088u;         // Stack hit 2
    public const uint AidStockBreak3 = 43089u;         // Stack hit 3
    public const uint AidStockBreak4 = 43090u;         // Stack hit 4
    public const uint AidRosebloodBloom = 43093u;      // Raidwide (3.9s, ER=50)
    public const uint AidPerfumedQuietusEnrage = 43095u; // Enrage (25.1s, ER=50)
    public const uint AidThunderIIILarge = 43101u;     // CastType 6, Omen 647 (5s, ER=6)
    public const uint AidThunderIIISmall = 43102u;     // CastType 6, Omen 647 (7s, ER=4)
    public const uint AidExplosion1 = 43106u;          // Omen 638: hori_trap_o1v (7s, ER=3)
    public const uint AidExplosion2 = 43107u;          // Omen 639: hori_2trap_o1v (7s, ER=3)
    public const uint AidExplosion3 = 43108u;          // Omen 640: hori_3trap_o1v (7s, ER=3)
    public const uint AidPowerBreakA = 43112u;         // Rect 24x32 half-room cleave (6s, Omen 2)
    public const uint AidPowerBreakB = 43113u;         // Rect 24x32 half-room cleave (6s, Omen 2)
    public const uint AidHolyHazard = 43126u;          // CastType 13, no Omen, 120-deg cone (7.7s, ER=24)
    public const uint AidThornedCatharsis = 43127u;    // Raidwide (5s, ER=50)
    public const uint AidSpecterOfTheLost = 43129u;    // CastType 13, no Omen, tankbuster cone (5.7s, ER=50)
    public const uint AidThunderIIIMedium = 43439u;    // CastType 6, Omen 647 (6.0s, ER=4)
    public const uint AidThunderIIIShort = 43440u;     // CastType 6, Omen 647 (5.7s, ER=4)
    public const uint AidThunderIIILargeLong = 43441u; // CastType 6, Omen 647 (7.0s, ER=6)
    public const uint AidMagicOrbSpawn = 43442u;       // Spawns magic orb to activate a rose tile
    public const uint AidMagicOrbLand = 43443u;        // Orb lands and lights the target sector ~1s later
    public const uint AidPhaseKnockback = 43479u;      // Omen 393: nockback_ex_omen01k1 (5s, ER=50)

    // Verified normal-mode Headmarker IDs.
    public const uint IconSpecterTb = 471u;
    public const uint IconShock = 581u;
    public const uint IconStockBreak = 590u;

    private const float ThirtyDegRad = 0.5235988f;
    private const float SixtyDegRad = 1.0471976f;
    private const float TankBusterHalfAngleRad = 0.3926991f;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T04zeleniaEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms));
        b.Oid(OidBoss, 10, isBoss: true);

        // Power Break half-room cleaves (Omen 2, XA=64 -> half-width 32y, length 24y).
        b.SimpleAoe(AidPowerBreakA, HazardShape.Rect, 24f, 32f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidPowerBreakB, HazardShape.Rect, 24f, 32f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidThornedCatharsis, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidValorousAscension, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidValorousAscension, statusId: 0u, severity: 2, hintCode: "raidwide", resolveActionId: AidValorousAscension2);
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidValorousAscension, statusId: 0u, severity: 2, hintCode: "raidwide", resolveActionId: AidValorousAscension3);
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidValorousAscension2, statusId: 0u, severity: 2, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidValorousAscension3, statusId: 0u, severity: 2, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRosebloodBloom, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidPhaseKnockback, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidStockBreakVisual, statusId: 0u, severity: 3, hintCode: "stack_multi");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidStockBreak1, statusId: 0u, severity: 2, hintCode: "stack_multi");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidStockBreak2, statusId: 0u, severity: 2, hintCode: "stack_multi");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidStockBreak3, statusId: 0u, severity: 2, hintCode: "stack_multi");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidStockBreak4, statusId: 0u, severity: 2, hintCode: "stack_multi");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidPerfumedQuietusEnrage, statusId: 0u, severity: 5, hintCode: "enrage");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Phase transition radial knockback (ignores knockback immunity).
        ActivatePersistentComponent(new KnockbackComponent(this, AidPhaseKnockback, 10f, isRadial: true, ignoreImmunity: true, isDrawIn: false));

        // Thunder Slash 60-deg cone pair (shared queue across 43082/43083; emit at most 2 earliest casts by EndSec to prevent 360-deg lockout).
        ActivatePersistentComponent(new ThunderSlashComponent(this));

        // Alexandrian Thunder IV (CastType 6 blind spot in AutoHazardSensor): 8y circle and 8..24y donut.
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidThunderIVCircle, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.7f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidThunderIVDonut, HazardShape.Donut, 24f, 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.7f));

        // Single-ring 6-sector Roseblood floor conduction + Alexandrian Thunder III + Magic Orb tile activation.
        ActivatePersistentComponent(new RoseFloorAndThunderComponent(this));

        // Explosion towers (Omen 638/639/640).
        ActivatePersistentComponent(new TowerComponent(this, AidExplosion1, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new TowerComponent(this, AidExplosion2, defaultRadiusYalms: 3f, defaultMinSoakers: 2, defaultMaxSoakers: 2));
        ActivatePersistentComponent(new TowerComponent(this, AidExplosion3, defaultRadiusYalms: 3f, defaultMinSoakers: 3, defaultMaxSoakers: 3));
        ActivatePersistentComponent(new TowerComponent(this, AidExplosionShort2, defaultRadiusYalms: 3f, defaultMinSoakers: 2, defaultMaxSoakers: 2));
        ActivatePersistentComponent(new TowerComponent(this, AidExplosionShort3, defaultRadiusYalms: 3f, defaultMinSoakers: 3, defaultMaxSoakers: 3));

        // Shock puddles (HM 581 pre-warning + 43058-43063 multi-actor puddles).
        ActivatePersistentComponent(new ShockPuddleComponent(this));
        ActivatePersistentComponent(new StockBreakComponent(this));

        // Holy Hazard 120-deg cone and Specter of the Lost tankbuster cone (HM 471).
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidHolyHazard, HazardShape.Cone, 24f, SixtyDegRad, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 50f, TankBusterHalfAngleRad, actionId: AidSpecterOfTheLost, iconId: IconSpecterTb, tetherId: 0u, isTankBuster: true));
    }

    private static bool CircleIntersectsDonutSector(Vector2 circleCenter, float circleRadius, Vector2 sectorCenter, float innerR, float outerR, float facingRad, float halfAngleRad)
    {
        var delta = circleCenter - sectorCenter;
        var dist = delta.Length();
        if (dist + circleRadius < innerR || dist - circleRadius > outerR)
            return false;
        if (dist <= circleRadius + 1e-4f)
            return true;
        var dir = new Vector2(MathF.Sin(facingRad), MathF.Cos(facingRad));
        var cosAngle = Math.Clamp(Vector2.Dot(delta / dist, dir), -1f, 1f);
        var angleDiff = MathF.Acos(cosAngle);
        var angRadius = MathF.Asin(Math.Clamp(circleRadius / dist, 0f, 1f));
        return angleDiff <= halfAngleRad + angRadius;
    }

    /// <summary>
    /// Tracks normal-mode single-ring 6-sector Roseblood floor tiles (MapEffect 0x04..0x09, innerR=4y, outerR=16y),
    /// center 4y hole (MapEffect 0x01), magic orb activations (43443), and Alexandrian Thunder III conduction waves.
    /// </summary>
    private sealed class RoseFloorAndThunderComponent : EncounterComponent
    {
        private const int TileCount = 6;
        private const int MaxThunders = 12;

        // Index 0..5 maps to MapEffect.Index 0x04..0x09: N(180), NE(+120), SE(+60), S(0), SW(-60), NW(-120).
        private static readonly float[] TileAnglesRad =
        [
            MathF.PI,
            MathF.PI * 2f / 3f,
            MathF.PI / 3f,
            0f,
            -MathF.PI / 3f,
            -MathF.PI * 2f / 3f
        ];

        private struct ThunderEntry
        {
            public uint Seq;
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Radius;
            public float EndSec;
        }

        private readonly bool[] _tileActive = new bool[TileCount];
        private readonly ThunderEntry[] _thunders = new ThunderEntry[MaxThunders];
        private int _thunderCount;
        private uint _nextSeq = 1u;
        private bool _orbPending;
        private int _predictedOrbTileIdx = -1;

        public RoseFloorAndThunderComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_tileActive, 0, _tileActive.Length);
            Array.Clear(_thunders, 0, _thunderCount);
            _thunderCount = 0;
            _nextSeq = 1u;
            _orbPending = false;
            _predictedOrbTileIdx = -1;
            Module.ClearArenaModifier(ModIdCenterHole);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidThunderIIILarge);
            sink.RegisterOwnedActionId(AidThunderIIISmall);
            sink.RegisterOwnedActionId(AidThunderIIIMedium);
            sink.RegisterOwnedActionId(AidThunderIIIShort);
            sink.RegisterOwnedActionId(AidThunderIIILargeLong);
            sink.RegisterOwnedActionId(AidMagicOrbSpawn);
            sink.RegisterOwnedActionId(AidMagicOrbLand);
            sink.RegisterOwnedTetherId(TetherMagicOrb);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherMagicOrb)
                _orbPending = true;
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index == 0x01)
            {
                if (mapEffect.State == 0x00020001u)
                {
                    var holeBounds = ArenaBoundsSpec.CustomDiff(ArenaCenterXZ, ArenaRadiusYalms, 0f, ArenaCenterXZ, RoseInnerRadiusYalms);
                    Module.SetArenaModifier(ModIdCenterHole, ModPrioCenterHole, ArenaModifierOp.ReplaceOuter, in holeBounds);
                }
                else if (mapEffect.State == 0x00080004u)
                {
                    Module.ClearArenaModifier(ModIdCenterHole);
                    Array.Clear(_tileActive, 0, _tileActive.Length);
                    _orbPending = false;
                    _predictedOrbTileIdx = -1;
                }
                return;
            }

            if (mapEffect.Index is >= 0x04 and <= 0x09)
            {
                var tileIdx = mapEffect.Index - 0x04;
                switch (mapEffect.State)
                {
                    case 0x00400100u:
                    case 0x00800040u:
                    case 0x10000040u:
                    case 0x00401000u:
                        _tileActive[tileIdx] = true;
                        break;
                    case 0x00010002u:
                    case 0x00040020u:
                    case 0x00040010u:
                    case 0x00080004u:
                        _tileActive[tileIdx] = false;
                        break;
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!TryGetThunderParams(cast.ActionId, out var radius, out var defaultDur))
                return;
            if (_thunderCount >= MaxThunders)
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + defaultDur;
            _thunders[_thunderCount++] = new ThunderEntry
            {
                Seq = _nextSeq++,
                CasterId = caster.EntityId,
                ActionId = cast.ActionId,
                OriginXZ = origin,
                Radius = radius,
                EndSec = endSec
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (TryGetThunderParams(cast.ActionId, out _, out _))
                RemoveThunder(caster.EntityId, cast.ActionId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (TryGetThunderParams(cast.ActionId, out _, out _))
                RemoveThunder(caster.EntityId, cast.ActionId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidMagicOrbSpawn)
            {
                _orbPending = true;
            }
            else if (cast.ActionId == AidMagicOrbLand)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var idx = FindNearestTileIndex(pos);
                if ((uint)idx < TileCount)
                    _tileActive[idx] = true;
                _orbPending = false;
                _predictedOrbTileIdx = -1;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _thunderCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _thunders[i].EndSec + 0.6f)
                    RemoveAt(i);
            }

            if (_orbPending)
            {
                var predicted = -1;
                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var actor = ref actors[i];
                    if (actor.DataId != OidMagicOrb || actor.IsDead)
                        continue;
                    if (Vector2.DistanceSquared(actor.PosXZ, ArenaCenterXZ) > 625f)
                        continue;
                    predicted = TryPredictOrbTargetTile(actor.PosXZ, actor.FacingRad, _tileActive);
                    if (predicted >= 0)
                        break;
                }
                _predictedOrbTileIdx = predicted;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var activeMask = 0;
            for (var s = 0; s < TileCount; s++)
            {
                if (_tileActive[s] || s == _predictedOrbTileIdx)
                    activeMask |= 1 << s;
            }

            for (var i = 0; i < _thunderCount; i++)
            {
                ref readonly var t = ref _thunders[i];
                var endSec = MathF.Max(world.NowSec + 0.15f, t.EndSec);
                var startSec = MathF.Max(world.NowSec, endSec - 0.35f);

                sink.SubmitHazard(HazardSpec.Circle(
                    t.OriginXZ, t.Radius, startSec, endSec,
                    id: HazardSpec.InstanceId(t.ActionId, (ulong)t.Seq << 8),
                    dangerWeight: 2.5f,
                    actionId: t.ActionId));

                // Expand connected active rose sectors using a 6-bit mask (zero heap allocation).
                var visitedMask = 0;
                var queueMask = 0;
                for (var s = 0; s < TileCount; s++)
                {
                    if ((activeMask & (1 << s)) == 0)
                        continue;
                    if (CircleIntersectsDonutSector(t.OriginXZ, t.Radius, ArenaCenterXZ, RoseInnerRadiusYalms, ArenaRadiusYalms, TileAnglesRad[s], ThirtyDegRad))
                        queueMask |= 1 << s;
                }

                while (queueMask != 0)
                {
                    for (var s = 0; s < TileCount; s++)
                    {
                        var bit = 1 << s;
                        if ((queueMask & bit) == 0)
                            continue;
                        queueMask &= ~bit;
                        if ((visitedMask & bit) != 0)
                            continue;
                        visitedMask |= bit;

                        var left = (s + TileCount - 1) % TileCount;
                        var right = (s + 1) % TileCount;
                        if ((activeMask & (1 << left)) != 0 && (visitedMask & (1 << left)) == 0)
                            queueMask |= 1 << left;
                        if ((activeMask & (1 << right)) != 0 && (visitedMask & (1 << right)) == 0)
                            queueMask |= 1 << right;
                    }
                }

                for (var s = 0; s < TileCount; s++)
                {
                    if ((visitedMask & (1 << s)) == 0)
                        continue;

                    sink.SubmitHazard(new HazardSpec
                    {
                        Id = HazardSpec.InstanceId(t.ActionId, ((ulong)t.Seq << 8) | (uint)(s + 1)),
                        ActionId = t.ActionId,
                        Shape = HazardShape.DonutSector,
                        Certainty = HazardCertainty.DeterministicStatic,
                        OriginXZ = ArenaCenterXZ,
                        FacingRad = TileAnglesRad[s],
                        Param1 = ArenaRadiusYalms,
                        Param2 = RoseInnerRadiusYalms,
                        Param3 = ThirtyDegRad,
                        TargetPartyMask = PartyBitMask.All8,
                        StartSec = startSec,
                        EndSec = endSec,
                        DangerWeight = 4.5f
                    });
                }
            }
        }

        private static bool TryGetThunderParams(uint actionId, out float radius, out float defaultDurationSec)
        {
            switch (actionId)
            {
                case AidThunderIIILarge:
                    radius = 6f; defaultDurationSec = 5.0f; return true;
                case AidThunderIIISmall:
                    radius = 4f; defaultDurationSec = 7.0f; return true;
                case AidThunderIIIMedium:
                    radius = 4f; defaultDurationSec = 6.0f; return true;
                case AidThunderIIIShort:
                    radius = 4f; defaultDurationSec = 5.7f; return true;
                case AidThunderIIILargeLong:
                    radius = 6f; defaultDurationSec = 7.0f; return true;
                default:
                    radius = 0f; defaultDurationSec = 0f; return false;
            }
        }

        private static int TryPredictOrbTargetTile(Vector2 orbPos, float facingRad, bool[] tileActive)
        {
            var dir = new Vector2(MathF.Sin(facingRad), MathF.Cos(facingRad));
            var bestIdx = -1;
            var bestPerp = 2.5f;
            for (var s = 0; s < TileCount; s++)
            {
                if (tileActive[s])
                    continue;
                var tc = ArenaCenterXZ + (new Vector2(MathF.Sin(TileAnglesRad[s]), MathF.Cos(TileAnglesRad[s])) * RoseTileSampleRadiusYalms);
                var delta = tc - orbPos;
                var proj = Vector2.Dot(delta, dir);
                if (proj <= 1.0f)
                    continue;
                var perp = MathF.Abs((delta.X * dir.Y) - (delta.Y * dir.X));
                if (perp < bestPerp)
                {
                    bestPerp = perp;
                    bestIdx = s;
                }
            }
            return bestIdx;
        }

        private static int FindNearestTileIndex(Vector2 posXZ)
        {
            var delta = posXZ - ArenaCenterXZ;
            if (delta.LengthSquared() < 1e-4f)
                return -1;
            var bestIdx = -1;
            var bestDot = -2f;
            var dir = Vector2.Normalize(delta);
            for (var s = 0; s < TileCount; s++)
            {
                var tileDir = new Vector2(MathF.Sin(TileAnglesRad[s]), MathF.Cos(TileAnglesRad[s]));
                var dot = Vector2.Dot(dir, tileDir);
                if (dot > bestDot)
                {
                    bestDot = dot;
                    bestIdx = s;
                }
            }
            return bestIdx;
        }

        private void RemoveThunder(ulong casterId, uint actionId, Vector2 posXZ)
        {
            for (var i = _thunderCount - 1; i >= 0; i--)
            {
                if (_thunders[i].ActionId != actionId)
                    continue;
                if ((casterId != 0UL && _thunders[i].CasterId == casterId)
                    || Vector2.DistanceSquared(_thunders[i].OriginXZ, posXZ) <= 4.0f)
                {
                    RemoveAt(i);
                    return;
                }
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _thunderCount - index - 1;
            if (remaining > 0)
                Array.Copy(_thunders, index + 1, _thunders, index, remaining);
            _thunders[--_thunderCount] = default;
        }
    }

    /// <summary>
    /// Shared queue for staggered Thunder Slash cones (43082/43083): emits at most the 2 earliest casts by EndSec
    /// across both action IDs combined so interleaved waves cannot emit 4 overlapping cones and cause 360-deg lockout.
    /// </summary>
    private sealed class ThunderSlashComponent : EncounterComponent
    {
        private const int MaxCasts = 12;
        private const float ConeRangeYalms = 24f;
        private const float DefaultDurationSec = 6.7f;

        private struct SlashEntry
        {
            public uint Seq;
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly SlashEntry[] _casts = new SlashEntry[MaxCasts];
        private int _count;
        private uint _nextSeq = 1u;

        public ThunderSlashComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_casts, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidThunderSlashA);
            sink.RegisterOwnedActionId(AidThunderSlashB);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidThunderSlashA or AidThunderSlashB))
                return;
            if (_count >= MaxCasts)
                return;

            _casts[_count++] = new SlashEntry
            {
                Seq = _nextSeq++,
                CasterId = caster.EntityId,
                ActionId = cast.ActionId,
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultDurationSec
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidThunderSlashA or AidThunderSlashB)
                RemoveEarliestMatching(caster.EntityId, cast.ActionId);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidThunderSlashA or AidThunderSlashB)
                RemoveEarliestMatching(caster.EntityId, cast.ActionId);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _casts[i].EndSec + 0.15f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var first = -1;
            var second = -1;
            var firstEnd = float.PositiveInfinity;
            var secondEnd = float.PositiveInfinity;
            for (var i = 0; i < _count; i++)
            {
                var e = _casts[i].EndSec;
                if (e < firstEnd)
                {
                    second = first;
                    secondEnd = firstEnd;
                    first = i;
                    firstEnd = e;
                }
                else if (e < secondEnd)
                {
                    second = i;
                    secondEnd = e;
                }
            }

            if (first >= 0)
                EmitOne(in world, sink, in _casts[first]);
            if (second >= 0)
                EmitOne(in world, sink, in _casts[second]);
        }

        private static void EmitOne(in EncounterWorldView world, IMechanicSink sink, in SlashEntry c)
        {
            var startSec = MathF.Max(world.NowSec, c.EndSec - 0.35f);
            var endSec = MathF.Max(world.NowSec, c.EndSec);
            sink.SubmitHazard(HazardSpec.Cone(
                c.OriginXZ,
                c.FacingRad,
                ConeRangeYalms,
                ThirtyDegRad,
                startSec,
                endSec,
                ownerEntityId: c.CasterId,
                id: HazardSpec.InstanceId(c.ActionId, c.Seq),
                actionId: c.ActionId));
        }

        private void RemoveEarliestMatching(ulong casterId, uint actionId)
        {
            var bestIdx = -1;
            var bestEnd = float.PositiveInfinity;
            for (var i = 0; i < _count; i++)
            {
                if (_casts[i].CasterId == casterId && _casts[i].ActionId == actionId && _casts[i].EndSec < bestEnd)
                {
                    bestEnd = _casts[i].EndSec;
                    bestIdx = i;
                }
            }
            if (bestIdx >= 0)
                RemoveAt(bestIdx);
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_casts, index + 1, _casts, index, rem);
            _casts[--_count] = default;
        }
    }

    /// <summary>
    /// Tracks Stock Break (HM 590 -> 43087-43090) multi-hit party stack target.
    /// </summary>
    private sealed class StockBreakComponent : EncounterComponent
    {
        private const float DurationSec = 11.0f;
        private const float StackRadiusYalms = 6f;

        private bool _active;
        private ulong _targetId;
        private float _endSec;

        public StockBreakComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _targetId = 0UL;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconStockBreak);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconStockBreak)
                return;
            var resolved = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (resolved == 0UL)
                return;
            _active = true;
            _targetId = resolved;
            _endSec = nowSec + DurationSec;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidStockBreak4)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _targetId == world.Player.EntityId)
                return;
            if (!world.TryFindActor(_targetId, out var tgt) || tgt.IsDead)
                return;

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly,
                TargetXZ = tgt.PosXZ,
                RadiusYalms = StackRadiusYalms,
                TargetEntityId = _targetId,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                Weight = 2.5f,
                StartSec = world.NowSec,
                EndSec = MathF.Max(world.NowSec + 0.25f, _endSec),
                IsMandatory = false
            });
        }
    }

    /// <summary>
    /// Tracks normal-mode Shock puddles: HM 581 pre-warning (8s lead, active in final 3s),
    /// per-entry CurrentActionId tracking (43058-43063), and multi-actor 43063 cleanup so the
    /// first overlapping helper finishing does not clear the puddle 0.5s early.
    /// </summary>
    private sealed class ShockPuddleComponent : EncounterComponent
    {
        private const int MaxMarks = 8;
        private const int MaxPuddles = 16;
        private const int MaxCastersPerPuddle = 8;
        private const float PuddleRadiusYalms = 4f;
        private const float PuddleDurationSec = 5.5f;
        private const float IconLeadSec = 8.0f;
        private const float IconActiveWindowSec = 3.0f;
        private const float DedupDistSq = 1.0f;

        private struct IconEntry
        {
            public ulong TargetId;
            public float EndSec;
        }

        private struct PuddleEntry
        {
            public Vector2 CenterXZ;
            public float StartSec;
            public float EndSec;
            public uint HazardId;
            public uint CurrentActionId;
            public int CasterCount;
        }

        private readonly IconEntry[] _marks = new IconEntry[MaxMarks];
        private int _markCount;
        private readonly PuddleEntry[] _puddles = new PuddleEntry[MaxPuddles];
        private readonly ulong[] _puddleCasters = new ulong[MaxPuddles * MaxCastersPerPuddle];
        private int _count;
        private uint _nextSeq = 1u;

        public ShockPuddleComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_marks, 0, _markCount);
            _markCount = 0;
            Array.Clear(_puddleCasters, 0, _count * MaxCastersPerPuddle);
            Array.Clear(_puddles, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidShockVisual);
            sink.RegisterOwnedActionId(AidShockLock);
            sink.RegisterOwnedActionId(AidShock1);
            sink.RegisterOwnedActionId(AidShock2);
            sink.RegisterOwnedActionId(AidShock3);
            sink.RegisterOwnedActionId(AidShock4);
            sink.RegisterOwnedActionId(AidShock5);
            sink.RegisterOwnedActionId(AidShock6);
            sink.RegisterOwnedHeadmarkerId(IconShock);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconShock)
                return;
            var resolved = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (resolved == 0UL)
                return;
            for (var i = 0; i < _markCount; i++)
            {
                if (_marks[i].TargetId == resolved)
                {
                    _marks[i].EndSec = nowSec + IconLeadSec;
                    return;
                }
            }
            if (_markCount < MaxMarks)
                _marks[_markCount++] = new IconEntry { TargetId = resolved, EndSec = nowSec + IconLeadSec };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidShockLock or AidShock1)
                _markCount = 0;

            if (cast.ActionId is AidShock1 or AidShock2 or AidShock3 or AidShock4 or AidShock5)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                UpsertPuddle(pos, cast.ActionId, caster.EntityId, nowSec);
            }
            else if (cast.ActionId == AidShock6)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                HandleFinalTick(pos, caster.EntityId, nowSec);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _markCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _marks[i].EndSec + 0.35f)
                    RemoveMarkAt(i);
            }
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _puddles[i].EndSec + 0.15f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _markCount; i++)
            {
                ref readonly var m = ref _marks[i];
                var rem = m.EndSec - world.NowSec;
                if (rem > IconActiveWindowSec || m.TargetId == world.Player.EntityId)
                    continue;
                if (!world.TryFindActor(m.TargetId, out var tgt) || tgt.IsDead)
                    continue;

                var endSec = MathF.Max(world.NowSec + 0.15f, m.EndSec);
                var startSec = MathF.Max(world.NowSec, endSec - 0.5f);
                sink.SubmitHazard(HazardSpec.Circle(
                    tgt.PosXZ, PuddleRadiusYalms, startSec, endSec,
                    certainty: HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: m.TargetId,
                    id: HazardSpec.InstanceId(AidShock1, m.TargetId),
                    dangerWeight: 2.5f,
                    actionId: AidShock1));
            }

            for (var i = 0; i < _count; i++)
            {
                ref readonly var p = ref _puddles[i];
                sink.SubmitHazard(HazardSpec.Circle(
                    p.CenterXZ,
                    PuddleRadiusYalms,
                    p.StartSec,
                    p.EndSec,
                    certainty: HazardCertainty.DeterministicStatic,
                    id: p.HazardId,
                    dangerWeight: 4f,
                    actionId: p.CurrentActionId));
            }
        }

        private void UpsertPuddle(Vector2 centerXZ, uint actionId, ulong casterId, float nowSec)
        {
            for (var i = 0; i < _count; i++)
            {
                if (Vector2.DistanceSquared(_puddles[i].CenterXZ, centerXZ) <= DedupDistSq)
                {
                    ref var e = ref _puddles[i];
                    if (nowSec + PuddleDurationSec > e.EndSec)
                        e.EndSec = nowSec + PuddleDurationSec;
                    e.CurrentActionId = actionId;
                    if (casterId != 0UL)
                        AddCasterToPuddle(i, casterId);
                    return;
                }
            }

            if (_count >= MaxPuddles)
                return;

            var idx = _count++;
            Array.Clear(_puddleCasters, idx * MaxCastersPerPuddle, MaxCastersPerPuddle);
            _puddles[idx] = new PuddleEntry
            {
                CenterXZ = centerXZ,
                StartSec = nowSec,
                EndSec = nowSec + PuddleDurationSec,
                HazardId = AidShock1 ^ (_nextSeq++ * 2654435761u),
                CurrentActionId = actionId,
                CasterCount = 0
            };
            if (casterId != 0UL)
                AddCasterToPuddle(idx, casterId);
        }

        private void HandleFinalTick(Vector2 centerXZ, ulong casterId, float nowSec)
        {
            var bestIdx = -1;
            var bestDistSq = DedupDistSq;
            for (var i = 0; i < _count; i++)
            {
                var dSq = Vector2.DistanceSquared(_puddles[i].CenterXZ, centerXZ);
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0)
                return;

            ref var e = ref _puddles[bestIdx];
            if (e.CasterCount == 0)
            {
                RemoveAt(bestIdx);
                return;
            }

            if (casterId != 0UL)
                RemoveCasterFromPuddle(bestIdx, casterId);

            if (e.CasterCount == 0)
                RemoveAt(bestIdx);
            else if (e.EndSec > nowSec + 0.6f)
                e.EndSec = nowSec + 0.6f;
        }

        private void AddCasterToPuddle(int puddleIdx, ulong casterId)
        {
            var baseOffset = puddleIdx * MaxCastersPerPuddle;
            var count = _puddles[puddleIdx].CasterCount;
            for (var i = 0; i < count; i++)
            {
                if (_puddleCasters[baseOffset + i] == casterId)
                    return;
            }
            if (count < MaxCastersPerPuddle)
            {
                _puddleCasters[baseOffset + count] = casterId;
                _puddles[puddleIdx].CasterCount = count + 1;
            }
        }

        private void RemoveCasterFromPuddle(int puddleIdx, ulong casterId)
        {
            var baseOffset = puddleIdx * MaxCastersPerPuddle;
            var count = _puddles[puddleIdx].CasterCount;
            for (var i = 0; i < count; i++)
            {
                if (_puddleCasters[baseOffset + i] == casterId)
                {
                    var last = count - 1;
                    _puddleCasters[baseOffset + i] = _puddleCasters[baseOffset + last];
                    _puddleCasters[baseOffset + last] = 0UL;
                    _puddles[puddleIdx].CasterCount = last;
                    return;
                }
            }
        }

        private void RemoveMarkAt(int index)
        {
            var remaining = _markCount - index - 1;
            if (remaining > 0)
                Array.Copy(_marks, index + 1, _marks, index, remaining);
            _marks[--_markCount] = default;
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
            {
                Array.Copy(_puddles, index + 1, _puddles, index, remaining);
                Array.Copy(
                    _puddleCasters, (index + 1) * MaxCastersPerPuddle,
                    _puddleCasters, index * MaxCastersPerPuddle,
                    remaining * MaxCastersPerPuddle);
            }
            _count--;
            _puddles[_count] = default;
            Array.Clear(_puddleCasters, _count * MaxCastersPerPuddle, MaxCastersPerPuddle);
        }
    }
}
