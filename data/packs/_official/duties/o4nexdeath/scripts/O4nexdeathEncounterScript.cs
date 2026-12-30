using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O4nexdeath;

/// <summary>
/// Encounter script for Deltascape V4.0 Normal ('o4nexdeath', Territory 694, CFC 255).
/// Verified against FFLogs v2 cleared logs (6g2kB34XHbRjN8qY#5, fVyxHwDBgLtJA9Nd#1), Lumina sqpack,
/// planmap.lgb (Cylinder center=(0,0) r=20), and extract-terrain (bgCol=1 at origin).
/// Clean Omen circle Blizzard III puddle (9404, Omen 1) is intentionally left to AutoHazardSensor.
/// </summary>
public sealed class O4nexdeathEncounterScript : EcsEncounterModule
{
    public const string Key = "o4nexdeath";
    public const uint MapTerritoryId = 694u;

    private const uint OidExdeath = 0x1E77u;
    private const uint OidExdeathClone = 0x1E78u;
    private const uint OidDeathlyVine = 0x1E79u;
    private const uint OidBlackHole = 0x1E7Au;

    private const uint AidDecisiveBattleShell = 9224u;
    private const uint AidDecisiveBattleProximity = 9226u;
    private const uint AidDoomShell = 9399u;
    private const uint AidVacuumWaveKb = 9400u;
    private const uint AidFire3Shell = 9401u;
    private const uint AidFire3Spread = 9402u;
    private const uint AidBlizzard3Shell = 9403u;
    private const uint AidThunder3TbShell = 9405u;
    private const uint AidThunder3TbResolve = 9406u;
    private const uint AidFire3PyreticRaidwide = 9407u;
    private const uint AidBlizzard3FreezeRaidwide = 9408u;
    private const uint AidThunder3Ring = 9409u;
    private const uint AidFlareShell = 9410u;
    private const uint AidFlareBait = 9411u;
    private const uint AidHolyShell = 9412u;
    private const uint AidHolyStack = 9413u;
    private const uint AidMeteorMain = 9414u;
    private const uint AidMeteorAlt = 9415u;
    private const uint AidBlackHoleRaidwide = 9416u;
    private const uint AidBlackSparkInstant = 9417u;
    private const uint AidCollisionInstant = 9418u;
    private const uint AidZombieBreath = 9419u;
    private const uint AidVineSweep = 9420u;

    private const uint IconFire3Spread = 25u;
    private const uint IconHolyStack = 62u;
    private const uint IconFlareBait = 87u;

    private const uint TetherElementalCue = 64u;

    private const uint StatusDoom = 910u;
    private const uint StatusPyretic = 960u;
    private const uint StatusDeepFreeze = 3480u;

    private static readonly uint[] OwnedShellActionIds =
    [
        AidDecisiveBattleShell,
        AidDecisiveBattleProximity,
        AidDoomShell,
        AidFire3Shell,
        AidBlizzard3Shell,
        AidThunder3TbResolve,
        AidFlareShell,
        AidHolyShell,
        AidBlackSparkInstant,
        AidCollisionInstant
    ];

    private static readonly uint[] OwnedTetherIdsList = [TetherElementalCue];

    public O4nexdeathEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Arena bounds verified real (not placeholder): planmap.lgb EventRange Cylinder center=(0,0) r=20,
        // extract-terrain bgCol=1 (z3o5_a1_flo04.pcb at origin), FFLogs envelopes within r=19.61y.
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(OidExdeath, 10, isBoss: true);
        b.Oid(OidExdeathClone, 11, isBoss: false);
        b.Oid(OidDeathlyVine, 12, isBoss: false);
        b.Oid(OidBlackHole, 13, isBoss: false);

        // Explicit Lumina durations and geometry (fixes 4.0s defaults and adds no-Omen Zombie Breath cone).
        b.SimpleAoe(AidVineSweep, HazardShape.Cone, 24.2f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.5f);
        b.SimpleAoe(AidThunder3Ring, HazardShape.Circle, 14.8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5f);
        b.SimpleAoe(AidZombieBreath, HazardShape.Cone, 20f, 1.047f, 0f, AoeOriginSource.SourceActor, isCharge: false, defaultDurationSec: 3f);

        // Stay/move polarity debuffs verified in both FFLogs clears (Fire III -> 960 Pyretic, Blizzard III -> 3480 Deep Freeze).
        b.StayMoveStatus(StatusPyretic, StatusFactPolarity.Pyretic);
        b.StayMoveStatus(StatusDeepFreeze, StatusFactPolarity.Freezing);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidMeteorAlt, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidMeteorMain, statusId: 0u, severity: 4, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidFire3PyreticRaidwide, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBlizzard3FreezeRaidwide, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBlackHoleRaidwide, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidThunder3TbShell, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: StatusDoom, severity: 4, hintCode: "cleanse_doom");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new ExdeathOwnershipComponent(this, OwnedShellActionIds, OwnedTetherIdsList));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: OidBlackHole, dropActionId: 0u));
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Circle, 12f, 0f, actionId: AidFlareBait, iconId: IconFlareBait,
            tetherId: 0u, isTankBuster: false, centerAtTarget: true, defaultDurationSec: 5f));
        ActivatePersistentComponent(new StackWithIconComponent(this, IconHolyStack, AidHolyStack, 6f, durationSec: 5.1f));
        ActivatePersistentComponent(new KnockbackComponent(this, AidVacuumWaveKb, 11f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidFire3Spread, 4f, suppressHeadmarkerId: IconFire3Spread, defaultDurationSec: 4f));
    }

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    /// <summary>
    /// Registers verified non-hazard shells, instant resolves, Omen 27 proximity cast,
    /// and NPC-to-NPC elemental tether 64u so AutoHazardSensor does not emit spurious shapes.
    /// </summary>
    private sealed class ExdeathOwnershipComponent : EncounterComponent
    {
        private readonly uint[] _actionIds;
        private readonly uint[] _tetherIds;

        public ExdeathOwnershipComponent(EncounterModule module, uint[] actionIds, uint[] tetherIds)
            : base(module)
        {
            _actionIds = actionIds;
            _tetherIds = tetherIds;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < _actionIds.Length; i++)
                sink.RegisterOwnedActionId(_actionIds[i]);
            for (var i = 0; i < _tetherIds.Length; i++)
                sink.RegisterOwnedTetherId(_tetherIds[i]);
        }
    }
}
