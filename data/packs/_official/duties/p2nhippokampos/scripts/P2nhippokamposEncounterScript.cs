using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P2nhippokampos;

/// <summary>
/// Encounter script for Asphodelos: The Second Circle Normal (p2nhippokampos, Territory 1004, CFC 810).
/// Verified against FFLogs kills r2TpXgGZLfKBkdxw#1 and 6NBZyx42HqjKWn1v#5 plus Lumina data.
/// </summary>
public sealed class P2nhippokamposEncounterScript : EcsEncounterModule
{
    public const string Key = "p2nhippokampos";
    public const uint MapTerritoryId = 1004u;

    // Verified P2N actor data IDs (Savage variants excluded).
    private const uint OidHippokamposBody = 0x3599u;      // 13721: Primary boss body
    private const uint OidHippokamposHead = 0x359Au;      // 13722: Detached head (Spoken Cataract / Coherence)
    private const uint OidDetachedHead = 0x3869u;         // 14441: Dissociation head (rect dash)

    // Verified P2N action IDs (Savage-exclusive IDs excluded).
    private const uint AidSewageDeluge = 26614u;          // 5.0s raidwide (floods arena)
    private const uint AidSpokenCataractCone1 = 26615u;   // 7.0s 180-deg cone (Omen 194)
    private const uint AidSpokenCataractCone2 = 26616u;   // 7.0s 180-deg cone (Omen 194)
    private const uint AidSpokenCataractCone3 = 26617u;   // 7.0s 180-deg cone (Omen 194)
    private const uint AidSpokenCataractRect1 = 26621u;   // 7.0s rect 100x7.5 (Omen 182)
    private const uint AidSpokenCataractRect2 = 26622u;   // 7.0s rect 100x7.5 (Omen 182)
    private const uint AidCoherenceProximity = 26624u;    // Instant proximity flare resolve (clears HM 87)
    private const uint AidCoherenceCast = 26625u;         // 5.0s boss cast shell
    private const uint AidCoherenceLineStack = 26626u;    // Instant line stack 60x3
    private const uint AidUnknown6803 = 26627u;           // Instant post-Coherence helper
    private const uint AidDissociationCast = 26628u;      // 4.0s boss cast shell
    private const uint AidUnknown6805 = 26629u;           // Instant helper
    private const uint AidDissociationRect = 26630u;      // 8.0s rect 50x10 (Omen 182)
    private const uint AidShockwaveKb = 26631u;           // 6.0s radial knockback (Omen 348)
    private const uint AidTaintedFloodCast = 26632u;      // 3.0s boss cast shell
    private const uint AidTaintedFloodSpread = 26633u;    // 5.2s spread (ER=6, HM 310)
    private const uint AidPredatorySightCast = 26634u;    // 4.0s boss cast shell
    private const uint AidPredatorySightHelper = 26635u;  // 5.0s helper cast shell
    private const uint AidSewageEruptionCast = 26636u;    // 4.0s boss cast shell
    private const uint AidSewageEruptionAoe = 26637u;     // 4.0s circle (ER=6, Omen 181)
    private const uint AidDoubledImpact = 26638u;         // 5.0s shared tankbuster (ER=6, HM 259)
    private const uint AidMurkyDepths = 26639u;           // 5.0s raidwide (ER=60)
    private const uint AidUnknown6835 = 26677u;           // Instant Spoken Cataract helper
    private const uint AidCoherenceLineCue = 27924u;      // Instant line-stack cue (starts LineStack)

    // Verified P2N headmarkers (all 4 markers observed in both FFLogs kills).
    private const uint IconPredatorySight = 55u;          // 0x0037: Mark of Easy Prey stack together
    private const uint IconCoherenceFlare = 87u;          // 0x0057: Coherence proximity spread -> 26624u
    private const uint IconDoubledImpact = 259u;          // 0x0103: Shared tankbuster -> 26638u
    private const uint IconTaintedFlood = 310u;           // 0x0136: Party spread -> 26633u

    // Verified P2N status for Predatory Sight pairing.
    private const uint StatusMarkOfEasyPrey = 2767u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P2nhippokamposEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 17.5f, 22.5f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Raid/P2NHippokampos/P2NHippokampos.cs + P2N FFLogs verification
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 17.5f, 22.5f, 0f));
        b.Oid(OidHippokamposBody, 10, isBoss: true);
        b.Oid(OidHippokamposHead, 20, isBoss: false);
        b.Oid(OidDetachedHead, 20, isBoss: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidMurkyDepths, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidSewageDeluge, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new HippokamposOwnershipComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSewageEruptionAoe, HazardShape.Circle, 6f, 0f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidDissociationRect, HazardShape.Rect, 50f, 10f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSpokenCataractRect2, HazardShape.Rect, 100f, 7.5f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSpokenCataractRect1, HazardShape.Rect, 100f, 7.5f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSpokenCataractCone3, HazardShape.Cone, 60f, 1.571f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSpokenCataractCone2, HazardShape.Cone, 60f, 1.571f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSpokenCataractCone1, HazardShape.Cone, 60f, 1.571f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidShockwaveKb, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new StackTogetherComponent(
            this, IconPredatorySight, statusId: StatusMarkOfEasyPrey, radiusYalms: 3f, durationSec: 4.9f, resolveActionId: 0u));
        ActivatePersistentComponent(new LineStackComponent(
            this, 0u, AidCoherenceLineStack, lengthYalms: 60f, halfWidthYalms: 3f, durationSec: 8.3f, castActionId: AidCoherenceLineCue));
        ActivatePersistentComponent(new SpreadFromIconComponent(
            this, IconCoherenceFlare, 15f, durationSec: 5.8f, clearActionId: AidCoherenceProximity));
        ActivatePersistentComponent(new SharedTankbusterComponent(
            this, 6f, actionId: AidDoubledImpact, iconId: IconDoubledImpact, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidTaintedFloodSpread, 6f, suppressHeadmarkerId: IconTaintedFlood, defaultDurationSec: 5.2f));
    }

    private sealed class HippokamposOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Verified P2N cast shells and instant helper events.
            sink.RegisterOwnedActionId(AidCoherenceCast);
            sink.RegisterOwnedActionId(AidUnknown6803);
            sink.RegisterOwnedActionId(AidDissociationCast);
            sink.RegisterOwnedActionId(AidUnknown6805);
            sink.RegisterOwnedActionId(AidTaintedFloodCast);
            sink.RegisterOwnedActionId(AidPredatorySightCast);
            sink.RegisterOwnedActionId(AidPredatorySightHelper);
            sink.RegisterOwnedActionId(AidSewageEruptionCast);
            sink.RegisterOwnedActionId(AidUnknown6835);
        }
    }
}
