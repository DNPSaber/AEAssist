using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P4nhesperos;

/// <summary>
/// Verified encounter script for Asphodelos: The Fourth Circle Normal ('p4nhesperos', T1008 / CFC 800).
/// Built from local Lumina geometry, FFLogs v2 normal kill logs (diff=100), and community cross-checks.
/// Strictly isolated from p4s1/p4s2 savage IDs (0x35FD/0x3600/28280).
/// </summary>
public sealed class P4nhesperosEncounterScript : EcsEncounterModule
{
    public const string Key = "p4nhesperos";
    public const uint MapTerritoryId = 1008u;

    // Verified P4N Boss & Add OIDs.
    public const uint OidBoss = 0x3602u;                  // 13826 Hesperos (Normal)
    public const uint OidExplosiveAether = 0x3603u;       // 13827 Explosive Aether orb

    // Verified P4N core actions.
    public const uint AidAcidMekhaneSpread = 27192u;      // 8-player spread (5s, er=5, HM 96)
    public const uint AidLavaMekhaneStack = 27193u;       // Party stack (5s, er=6)
    public const uint AidWellMekhaneKb = 27194u;          // P0 missing Water Pinax knockback (1s, Omen 348)
    public const uint AidLevinstrikeProximity = 27195u;   // Lightning Pinax proximity (2s, er=60, Omen 251)
    public const uint AidBloodrake = 27200u;              // Raidwide (5s, er=40)
    public const uint AidDecollation = 27217u;            // Raidwide (5s, er=40)
    public const uint AidBeloneTowerA = 27204u;           // P0 missing Belone role tower (10s, er=4, no Omen)
    public const uint AidBeloneTowerB = 27205u;           // P0 missing Belone role tower (10s, er=4, no Omen)
    public const uint AidBeloneTowerC = 27206u;           // P0 missing Belone role tower (10s, er=4, no Omen)
    public const uint AidShiftingStrikeCone = 27214u;     // 120-deg cone (8.5s, er=60, Omen 5)
    public const uint AidShiftingStrikeKb = 28082u;       // Radial knockback (8.7s, Omen 348)
    public const uint AidHellskewer = 27215u;             // Line rect (5s, 60x6y, Omen 2)
    public const uint AidElegantEvisceration = 27216u;    // Single-target tankbuster (5s, er=5, HM 218)

    // Verified Headmarker & Tether IDs (from FFLogs RcJmnZxgNHDArLt6#1 & vMpRFkr7NtCDYzBx#1).
    public const uint IconAcidSpread = 96u;               // 0x0060 -> 27192
    public const uint IconElegantEviscerationTb = 218u;   // 0x00DA -> 27216
    public const uint IconShiftingCape = 312u;            // 0x0138 -> 27210/27214 (NPC marker)
    public const uint IconShiftingSword = 313u;           // 0x0139 -> 28079/28081/28082 (NPC marker)
    public const uint TetherExplosiveOrb = 17u;           // 0x0011 -> 13827 Explosive Aether orb

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P4nhesperosEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Arena 40x40y verified by both FFLogs live envelopes (hw=16.56..18.62, hl=18.01..18.51).
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidExplosiveAether, 6, isBoss: false);

        b.SimpleAoe(AidShiftingStrikeCone, HazardShape.Cone, 60f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 8.5f);
        b.SimpleAoe(AidHellskewer, HazardShape.Rect, 60f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDecollation, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBloodrake, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidLevinstrikeProximity, statusId: 0u, severity: 3, hintCode: "proximity_aoe");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidElegantEvisceration, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Lava Mekhane stack (27193, er=6).
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidLavaMekhaneStack, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5.0f));
        // Acid Mekhane 8-player spread (27192, er=5) with verified Headmarker 96 (0x0060).
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidAcidMekhaneSpread, 5f, suppressHeadmarkerId: IconAcidSpread, defaultDurationSec: 5.0f));
        // Shifting Strike radial knockback (28082).
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidShiftingStrikeKb, 25f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        // Well Mekhane Water Pinax knockback (27194, Omen 348): P0 fix preventing wall-knockback death.
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidWellMekhaneKb, 25f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        // Elegant Evisceration tankbuster (27216, er=5) with verified Headmarker 218 (0x00DA).
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Circle, 5f, 0f, actionId: AidElegantEvisceration,
            iconId: IconElegantEviscerationTb, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5.0f));
        // Belone role towers (27204/27205/27206, er=4, no Omen): P0 fix stopping AutoHazardSensor from fleeing towers.
        ActivatePersistentComponent(new TowerComponent(
            this, AidBeloneTowerA, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 8));
        ActivatePersistentComponent(new TowerComponent(
            this, AidBeloneTowerB, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 8));
        ActivatePersistentComponent(new TowerComponent(
            this, AidBeloneTowerC, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 8));
        // Non-hazard cast shells, NPC Shifting Strike markers (312/313), and Explosive Aether orb tether (17).
        ActivatePersistentComponent(new HesperosOwnershipComponent(this));
    }

    /// <summary>
    /// Explicitly owns non-hazard cast shells, NPC Shifting Strike markers (312/313),
    /// and Explosive Aether orb tether (17) so AutoHazardSensor does not emit spurious circles or capsule walls.
    /// </summary>
    private sealed class HesperosOwnershipComponent : EncounterComponent
    {
        public HesperosOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(27082u);
            sink.RegisterOwnedActionId(27083u); // Setting the Scene shell
            sink.RegisterOwnedActionId(27084u);
            sink.RegisterOwnedActionId(27085u);
            sink.RegisterOwnedActionId(27086u);
            sink.RegisterOwnedActionId(27087u); // Pinax shell
            sink.RegisterOwnedActionId(27097u); // Belone Coils shell
            sink.RegisterOwnedActionId(27101u); // Belone Impact shell
            sink.RegisterOwnedActionId(27196u); // Acid Pinax shell
            sink.RegisterOwnedActionId(27198u); // Well Pinax shell
            sink.RegisterOwnedActionId(27199u); // Levinstrike Pinax shell
            sink.RegisterOwnedActionId(27201u); // Orb resolve
            sink.RegisterOwnedActionId(27203u); // Orb resolve
            sink.RegisterOwnedActionId(27209u); // Tower punish wipe
            sink.RegisterOwnedActionId(27210u); // Shifting Strike N shell
            sink.RegisterOwnedActionId(27211u); // Shifting Strike S shell
            sink.RegisterOwnedActionId(28078u); // Shifting Strike N shell
            sink.RegisterOwnedActionId(28079u); // Shifting Strike S shell
            sink.RegisterOwnedActionId(28081u); // Shifting Strike W shell

            sink.RegisterOwnedHeadmarkerId(IconShiftingCape);
            sink.RegisterOwnedHeadmarkerId(IconShiftingSword);
            sink.RegisterOwnedTetherId(TetherExplosiveOrb);
        }
    }
}
