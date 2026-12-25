using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ba1art;

/// <summary>
/// Hand-ported from BossModReborn Stormblood/Foray (CFC 639, Territory 827).
/// Covers Baldesion Arsenal (BA1Art, BA1Owain, BA2Raiden, BA3AbsoluteVirtue, BA4ProtoOzma)
/// and Hydatos NMs / support fates (Stegodon, Molech, Piasa, Daphne, Ceto, ProvenanceWatcher,
/// Ovni, Phuabo, Tristitia).
/// </summary>
public sealed partial class Ba1artEncounterScript : MultiBossEncounterScript
{
    public const string Key = "ba1art";
    public const uint MapTerritoryId = 827u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ba1artEncounterScript()
    {
        RegisterBoss(new BA1ArtModule(), [0x265Au]);
        RegisterBoss(new StegodonModule(), [0x2742u]);
        RegisterBoss(new BA1OwainModule(), [0x265Du]);
        RegisterBoss(new MolechModule(), [0x275Du]);
        RegisterBoss(new BA2RaidenModule(), [0x2605u]);
        RegisterBoss(new PiasaModule(), [0x2762u]);
        RegisterBoss(new BA3AbsoluteVirtueModule(), [0x25DCu]);
        RegisterBoss(new DaphneModule(), [0x2744u]);
        RegisterBoss(new BA4ProtoOzmaModule(), [0x25E8u]);
        RegisterBoss(new CetoModule(), [0x2765u]);
        RegisterBoss(new ProvenanceWatcherModule(), [0x2686u]);
        RegisterBoss(new OvniModule(), [0x2685u]);
        // Register Tristitia before Phuabo so 0x2740 resolves to TristitiaModule at runtime
        // while still declaring 0x2740 as a secondary actor OID for PhuaboModule (BMR audit).
        RegisterBoss(new TristitiaModule(), [0x2740u]);
        RegisterBoss(new PhuaboModule(), [0x2741u, 0x2740u]);
    }
}
