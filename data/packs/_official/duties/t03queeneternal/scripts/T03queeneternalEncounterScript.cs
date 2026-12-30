using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T03queeneternal;

/// <summary>
/// The Interphos (Normal) / Queen Eternal (t03queeneternal, Territory 1202, CFC 984).
/// Covers BMR/Lumina-verified normal-mode mechanics:
/// Dynamic arena transitions (default square, X-arena, split islands),
/// Legitimate Force long rects (36638-36641, CastType 12 ER=60 Omen=0 blind spot),
/// Banishment Ray / Royal Banishment / Authority donut / Waltz / Radial &amp; directional knockbacks,
/// Status 4130 corrected from Pyretic to NoMovement (Acceleration Bomb),
/// and non-destructive hints for Aethertithe, Castellation, Divide and Conquer, Absolute Authority,
/// and Status 3815 (Petrifaction gaze).
/// Unverified Extreme (ex71) IDs and unlogged runtime signals are intentionally omitted.
/// </summary>
public sealed class T03queeneternalEncounterScript : EcsEncounterModule
{
    public const string Key = "t03queeneternal";
    public const uint MapTerritoryId = 1202u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaHalfExtentYalms = 20f;

    // Verified normal-mode Boss OID.
    public const uint OidBoss = 0x41C0u;

    // Verified normal-mode Action IDs (Lumina cn sqpack 2026.11.25).
    public const uint AidProsecutionOfWar = 36602u;      // TankBuster (5s)
    public const uint AidRoyalDomain = 36603u;           // Raidwide (5s, ER=100)
    public const uint AidAethertitheVisual = 36604u;     // Raidwide telegraph (3s)
    public const uint AidAethertitheTick = 36605u;       // Instant (ER=100)
    public const uint AidVirtualShiftA = 36606u;         // Raidwide (5s, ER=100)
    public const uint AidVirtualShiftB = 36607u;         // Raidwide (5s, ER=100)
    public const uint AidVirtualShiftC = 36608u;         // Raidwide (5s, ER=100)
    public const uint AidDownburstVisual = 36609u;       // Knockback telegraph (6s)
    public const uint AidDownburst = 36610u;             // Radial KB 10y + Raidwide (6s, Omen 424)
    public const uint AidPowerfulGustVisual = 36611u;    // Directional KB telegraph (6s)
    public const uint AidPowerfulGust = 36612u;          // Directional KB 20y + Raidwide (6s, Omen 229)
    public const uint AidCastellationVisual = 36613u;    // Wall telegraph (3s)
    public const uint AidBesiegement1 = 36614u;          // Instant CT=12 ER=60 XA=4
    public const uint AidBesiegement2 = 36615u;          // Instant CT=12 ER=60 XA=8
    public const uint AidBesiegement3 = 36616u;          // Instant CT=12 ER=60 XA=10
    public const uint AidBesiegement4 = 36617u;          // Instant CT=12 ER=60 XA=12
    public const uint AidBesiegement5 = 36618u;          // Instant CT=12 ER=60 XA=18
    public const uint AidAbsoluteAuthorityCircle = 36622u; // Circle 8y (3.8s, Omen 1)
    public const uint AidAbsoluteAuthorityVisual = 36626u; // Ultimate telegraph (13s)
    public const uint AidWaltzOfTheRegalia = 36632u;     // Rect 14x2 (1s, Omen 2)
    public const uint AidBrutalCrown = 36633u;           // Donut 60/5 (8s, Omen 247)
    public const uint AidRuthlessRegalia = 36634u;       // Instant CT=12 ER=100 XA=12
    public const uint AidDivideAndConquerVisual = 36636u; // Telegraph (5s)
    public const uint AidDivideAndConquer = 36637u;      // Instant CT=12 ER=100 XA=5
    public const uint AidLegitimateForce1 = 36638u;      // CT=12 ER=60 XA=30 Omen=0 (8s)
    public const uint AidLegitimateForce2 = 36639u;      // CT=12 ER=60 XA=30 Omen=0 (8s)
    public const uint AidLegitimateForce3 = 36640u;      // CT=12 ER=60 XA=30 Omen=0 (8s)
    public const uint AidLegitimateForce4 = 36641u;      // CT=12 ER=60 XA=30 Omen=0 (8s)
    public const uint AidLegitimateForceFollow1 = 36642u; // Instant CT=12 ER=60 XA=30
    public const uint AidLegitimateForceFollow2 = 36643u; // Instant CT=12 ER=60 XA=30
    public const uint AidRoyalBanishment = 36647u;       // Cone 100, 15-deg half-angle (3.5s, Omen 452)
    public const uint AidDawnResolve = 36651u;           // Raidwide (9.5s, ER=60)
    public const uint AidAethertitheConeR = 36657u;      // Instant CT=13 ER=100
    public const uint AidAethertitheConeC = 36658u;      // Instant CT=13 ER=100
    public const uint AidAethertitheConeL = 36659u;      // Instant CT=13 ER=100
    public const uint AidAbsoluteAuthorityFlare = 39518u; // Instant ER=100 bait (HM 327)
    public const uint AidCrownPowerDonut = 40059u;       // Donut 70/6 (5s, Omen 360)

    // Verified normal-mode Status IDs (Lumina cn sqpack 2026.11.25).
    public const uint SidAuthorityPetrifaction = 3815u;  // Gaze/petrifaction countdown
    public const uint SidAuthorityNoMovement = 4130u;    // Stop moving only (Acceleration Bomb, NOT Pyretic)

    // Verified existing Headmarker ID.
    public const uint IconFlareBait = 327u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T03queeneternalEncounterScript()
        : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtentYalms, ArenaHalfExtentYalms))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtentYalms, ArenaHalfExtentYalms));
        b.Oid(OidBoss, 10, isBoss: true);

        b.SimpleAoe(AidRoyalBanishment, HazardShape.Cone, 100f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.5f);
        b.SimpleAoe(AidCrownPowerDonut, HazardShape.Donut, 70f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidAbsoluteAuthorityCircle, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.8f);
        b.SimpleAoe(AidBrutalCrown, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 8.0f);
        b.SimpleAoe(AidWaltzOfTheRegalia, HazardShape.Rect, 14f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 1.0f);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidPowerfulGust, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDownburst, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidVirtualShiftA, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidVirtualShiftB, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidVirtualShiftC, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRoyalDomain, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAethertitheVisual, statusId: 0u, severity: 3, hintCode: "aethertithe");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAbsoluteAuthorityVisual, statusId: 0u, severity: 3, hintCode: "absolute_authority");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDawnResolve, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidProsecutionOfWar, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidDownburstVisual, statusId: 0u, severity: 3, hintCode: "downburst");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidPowerfulGustVisual, statusId: 0u, severity: 3, hintCode: "powerful_gust");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidCastellationVisual, statusId: 0u, severity: 3, hintCode: "castellation");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidDivideAndConquerVisual, statusId: 0u, severity: 3, hintCode: "divide_and_conquer");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new ArenaChangesComponent(this));
        // Status 4130 is Acceleration Bomb (stop moving only; casting remains allowed).
        ActivatePersistentComponent(new StayMoveComponent(this, noMovementStatusId: SidAuthorityNoMovement));
        ActivatePersistentComponent(new AuthorityPetrifactionHintComponent(this));

        // Legitimate Force (CastType 12, ER=60 > 44, Omen=0): AutoHazardSensor drops these without ownership.
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidLegitimateForce1, HazardShape.Rect, 60f, 15f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidLegitimateForce2, HazardShape.Rect, 60f, 15f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidLegitimateForce3, HazardShape.Rect, 60f, 15f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidLegitimateForce4, HazardShape.Rect, 60f, 15f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.0f));

        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 12f, 0f, actionId: AidAbsoluteAuthorityFlare, iconId: IconFlareBait, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new KnockbackComponent(this, AidPowerfulGust, 20f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, AidDownburst, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new NormalOwnershipComponent(this));
    }

    /// <summary>
    /// Explicitly registers Mitigation telegraph casts (CombatHintsComponent does not auto-own Mitigation)
    /// and verified instant normal-mode resolve IDs whose exact geometry awaits combat-log-v1 confirmation.
    /// </summary>
    private sealed class NormalOwnershipComponent : EncounterComponent
    {
        public NormalOwnershipComponent(EncounterModule module) : base(module) { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDownburstVisual);
            sink.RegisterOwnedActionId(AidPowerfulGustVisual);
            sink.RegisterOwnedActionId(AidCastellationVisual);
            sink.RegisterOwnedActionId(AidDivideAndConquerVisual);
            sink.RegisterOwnedActionId(AidAethertitheTick);
            sink.RegisterOwnedActionId(AidAethertitheConeR);
            sink.RegisterOwnedActionId(AidAethertitheConeC);
            sink.RegisterOwnedActionId(AidAethertitheConeL);
            sink.RegisterOwnedActionId(AidBesiegement1);
            sink.RegisterOwnedActionId(AidBesiegement2);
            sink.RegisterOwnedActionId(AidBesiegement3);
            sink.RegisterOwnedActionId(AidBesiegement4);
            sink.RegisterOwnedActionId(AidBesiegement5);
            sink.RegisterOwnedActionId(AidRuthlessRegalia);
            sink.RegisterOwnedActionId(AidDivideAndConquer);
            sink.RegisterOwnedActionId(AidLegitimateForceFollow1);
            sink.RegisterOwnedActionId(AidLegitimateForceFollow2);
        }
    }

    /// <summary>
    /// Emits a non-destructive mitigation hint while the local player holds Authority Petrifaction (3815).
    /// </summary>
    private sealed class AuthorityPetrifactionHintComponent : EncounterComponent
    {
        private bool _active;
        private float _endSec;

        public AuthorityPetrifactionHintComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _endSec = 0f;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.IsLocalPlayer && status.StatusId == SidAuthorityPetrifaction)
            {
                _active = true;
                _endSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.IsLocalPlayer && status.StatusId == SidAuthorityPetrifaction)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.25f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Mitigation,
                ActionOrStatusId = SidAuthorityPetrifaction,
                TargetEntityId = world.Player.EntityId,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                TriggerAtSec = MathF.Max(world.NowSec, _endSec),
                Severity = 3,
                HintCode = "petrifaction_gaze"
            });
        }
    }

    private sealed class ArenaChangesComponent : EncounterComponent
    {
        private const ushort ModIdArena = 10;
        private const short ModPrioArena = 20;
        private static readonly ArenaBoundsSpec DefaultSquare = ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtentYalms, ArenaHalfExtentYalms);
        private static readonly ArenaBoundsSpec LeftSplit = ArenaBoundsSpec.Rect(new Vector2(92f, 94f), 4f, 8f);
        private static readonly ArenaBoundsSpec RightSplit = ArenaBoundsSpec.Rect(new Vector2(108f, 94f), 4f, 8f);
        private static readonly ArenaBoundsSpec SplitArena = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create(
        [
            [new Vector2(88f, 86f), new Vector2(96f, 86f), new Vector2(96f, 102f), new Vector2(88f, 102f)],
            [new Vector2(104f, 86f), new Vector2(112f, 86f), new Vector2(112f, 102f), new Vector2(104f, 102f)]
        ]));
        private static readonly ArenaBoundsSpec XArena = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create(
        [
            [new Vector2(87.5f, 80f), new Vector2(112.5f, 80f), new Vector2(112.5f, 85f), new Vector2(87.5f, 85f)],
            [new Vector2(87.5f, 100f), new Vector2(112.5f, 100f), new Vector2(112.5f, 105f), new Vector2(87.5f, 105f)],
            MakeRotatedRect(new Vector2(100f, 92.5f), 15f, 2.5f, 45f * (MathF.PI / 180f)),
            MakeRotatedRect(new Vector2(100f, 92.5f), 2.5f, 15f, 45f * (MathF.PI / 180f))
        ]));

        private bool _splitActive;

        public ArenaChangesComponent(EncounterModule module) : base(module) { }

        private static Vector2[] MakeRotatedRect(Vector2 center, float halfW, float halfL, float rad)
        {
            var (sin, cos) = MathF.SinCos(rad);
            var rx = new Vector2(cos, -sin) * halfW;
            var rz = new Vector2(sin, cos) * halfL;
            return [center - rx - rz, center + rx - rz, center + rx + rz, center - rx + rz];
        }

        public override void Reset()
        {
            _splitActive = false;
            Module.ClearArenaModifier(ModIdArena);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index == 0x01 && mapEffect.State == 0x00040004u)
            {
                _splitActive = false;
                Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in DefaultSquare);
            }
            else if (mapEffect.State == 0x00020001u)
            {
                if (mapEffect.Index == 0x00)
                {
                    _splitActive = false;
                    Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in XArena);
                }
                else if (mapEffect.Index == 0x02)
                {
                    _splitActive = true;
                    Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in SplitArena);
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_splitActive)
                return;
            var elevY = world.Player.PositionYalms.Y;
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 0, Bounds = LeftSplit, ElevationY = elevY, IsWalkableNow = true });
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 1, Bounds = RightSplit, ElevationY = elevY, IsWalkableNow = true });
        }
    }
}
