using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A4nmanipulator;

/// <summary>
/// Encounter script for Alexander - The Burden of the Father (a4nmanipulator, Territory 445, CFC 115).
/// Verified against live FFLogs Zone 6 encounter 17 (diff 100) kills Y2fbnrpXTKAxGd17#3 and RFqCZwG6H4knDLYW#117 plus Lumina data.
/// </summary>
public sealed class A4nmanipulatorEncounterScript : EcsEncounterModule
{
    public const string Key = "a4nmanipulator";
    public const uint MapTerritoryId = 445u;

    // Verified A4N actor DataIds (Zone 6 enc 17; Savage-exclusive variants excluded).
    private const uint OidManipulator = 0xF3Eu;          // 3902: Primary boss
    private const uint OidSteamGasket = 3905u;           // 0xF41: Discoid moving orb (4922 Explosion ER=4y)
    private const uint OidPanzerDoll = 0xF42u;           // 3906: Quarantine add
    private const uint OidJagdDoll = 0xF43u;             // 3907: Main-arena killable add (NOT a voidzone)

    // Verified A4N action IDs (all observed in both FFLogs kills and confirmed in Lumina).
    private const uint AidCarnageZero = 3934u;           // 3.0s CT=1 cast shell before 4x Laser Diffusion (4921)
    private const uint AidDiscoid = 3937u;               // 3.0s CT=1 cast shell paired with Icon 31 + Steam Gasket orbs
    private const uint AidEmergencyQuarantine = 3938u;   // 4.0s CT=1 cast shell triggering Quarantine (Status 932)
    private const uint AidCarnage = 3939u;               // 5.0s CT=1 cast shell paired with Tether 17 -> 4921
    private const uint AidMortalRevolution = 4013u;      // 6.0s CT=6 ER=50 raidwide transition damage (d=16 = 8x2)
    private const uint AidJudgmentNisiA = 5053u;         // 3.0s CT=1 cast shell -> Icon 37 -> Status 707
    private const uint AidJudgmentNisiB = 5054u;         // 3.5s CT=1 cast shell -> Icon 36 -> Status 708
    private const uint AidMortalRevolutionDummy = 5096u; // 6.0s CT=2 ER=10 dummy cast at (102,16), d=0 in both kills

    // Deliberately NOT owned so AutoHazardSensor keeps tracking valid Omen telegraphs:
    // 5072u (Seed of the Sky: cast=3.0s, CT=2, ER=5, Omen=1:general_1bf, targetArea=true)
    // Instant cast=0s resolves (no cast telegraph): 3936u, 4920u, 4921u, 4922u, 5047u.

    // Verified A4N headmarkers (all 3 observed in both FFLogs kills).
    private const uint IconDiscoid = 31u;                // 0x1F: 2x/fight -> Steam Gasket orb target (4922 ER=4y)
    private const uint IconNisiB = 36u;                  // 0x24: Decree Nisi B target (Status 708)
    private const uint IconNisiA = 37u;                  // 0x25: Decree Nisi A target (Status 707)

    // Verified A4N tether (observed 13x and 30x in the two FFLogs kills; resolves to 4921 ER=4y in 5.4-6.2s).
    private const uint TetherCarnage = 17u;              // 0x11: Steam Bit (0xF40) -> player laser tether

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A4nmanipulatorEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 24f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: A4N FFLogs Zone 6 enc 17 verification + Lumina
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 24f));
        b.Oid(OidManipulator, 10, isBoss: true);
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidCarnageZero, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidEmergencyQuarantine, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidMortalRevolution, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new ManipulatorOwnershipComponent(this));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: OidSteamGasket, dropActionId: 0u, moveHintLength: 3f));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidPanzerDoll, OidJagdDoll], priority: 10));
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Circle, 4f, 0f, actionId: 0u, iconId: 0u,
            tetherId: TetherCarnage, isTankBuster: false, defaultDurationSec: 6.0f));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconDiscoid, radiusYalms: 4f, durationSec: 5f));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconNisiB, radiusYalms: 3f, durationSec: 4f));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconNisiA, radiusYalms: 3f, durationSec: 4f));
    }

    private sealed class ManipulatorOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // CombatHintsComponent does not auto-register Mitigation action IDs.
            sink.RegisterOwnedActionId(AidCarnageZero);
            sink.RegisterOwnedActionId(AidEmergencyQuarantine);

            // Verified A4N non-Omen CT=1 cast shells and dummy transition cast (5096 deals 0 dmg at quarantine center).
            sink.RegisterOwnedActionId(AidDiscoid);
            sink.RegisterOwnedActionId(AidCarnage);
            sink.RegisterOwnedActionId(AidJudgmentNisiA);
            sink.RegisterOwnedActionId(AidJudgmentNisiB);
            sink.RegisterOwnedActionId(AidMortalRevolutionDummy);
        }
    }
}
