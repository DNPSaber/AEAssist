using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A1nfaust;

/// <summary>
/// Encounter script for Alexander - The Fist of the Father (Normal), duty 'a1nfaust' (Territory 442, CFC 112).
/// Stage 1: Faust (0x1160) and Sturm Doll (0x1161).
/// Stage 2: Oppressor (0x1162), Oppressor 0.5 (0x1163), Alarum (0x1164), helper (0x1165).
/// Verified exclusively against A1N FFLogs Zone 6 (enc 5000 / 14), Lumina Excel, and T442 LGB/terrain collision.
/// Excludes all A1S (Zone 7) IDs (3644-3668, 3711, OIDs 0xEBE-0xEC3).
/// </summary>
public sealed class A1nfaustEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a1nfaust";
    public const uint MapTerritoryId = 442u;

    private const uint OidFaust = 0x1160u;
    private const uint OidSturmDoll = 0x1161u;
    private const uint OidOppressor = 0x1162u;
    private const uint OidOppressor05 = 0x1163u;
    private const uint OidAlarum = 0x1164u;

    private const uint AidFaustKaltstrahl = 4370u;
    private const uint AidSturmDollKaltstrahl = 4372u;
    private const uint AidRoyalFount = 4374u;
    private const uint AidPhotonSpaser = 4376u;
    private const uint AidResinBomb = 4381u;
    private const uint AidSelfDetonate = 4383u;
    private const uint AidParticleCollision = 4391u;

    private const uint IconHydrothermalMissilePrey = 30u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A1nfaustEncounterScript()
    {
        RegisterBoss(new A1NFaustModule(), [OidFaust]);
        RegisterBoss(new A1NOppressorModule(), [OidOppressor, OidOppressor05]);
    }

    private sealed class A1NFaustModule : EcsEncounterModule
    {
        private static readonly ArenaBoundsSpec FaustArena =
            ArenaBoundsSpec.Rect(new Vector2(0f, -58.25f), 11f, 17f, 0f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A1NFaustModule()
            : base(FaustArena)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified vs planmap.lgb MapRange 5874032 and FFLogs Zone 6 enc 5000.
            b.BaseArena(FaustArena);
            b.Oid(OidFaust, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Un-telegraphed frontal cleaves (castSec=0, omen=0, ER=6 + hitbox margin).
            ActivatePersistentComponent(new CleaveComponent(
                this,
                AidFaustKaltstrahl,
                HazardShape.Cone,
                7.5f,
                0.785f,
                activeOnlyDuringCast: false,
                enemyOids: [OidFaust],
                originAtTarget: false));
            ActivatePersistentComponent(new CleaveComponent(
                this,
                AidSturmDollKaltstrahl,
                HazardShape.Cone,
                7f,
                0.785f,
                activeOnlyDuringCast: false,
                enemyOids: [OidSturmDoll],
                originAtTarget: false));
        }
    }

    private sealed class A1NOppressorModule : EcsEncounterModule
    {
        // Verified vs planmap.lgb EventRange 5787796, bgCol south wall Z=-187, and FFLogs Zone 6 enc 14 (Z down to -187.0).
        private static readonly ArenaBoundsSpec OppressorArena =
            ArenaBoundsSpec.Rect(new Vector2(0f, -162.5f), 19.5f, 24.5f, 0f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A1NOppressorModule()
            : base(OppressorArena)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(OppressorArena);
            b.Oid(OidOppressor, 10, isBoss: true);
            b.Oid(OidOppressor05, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidAlarum], priority: 10));

            // Un-telegraphed frontal cleave from both Oppressor and Oppressor 0.5 (ER=17 + ~4.5y hitbox = 21.5f).
            ActivatePersistentComponent(new CleaveComponent(
                this,
                AidRoyalFount,
                HazardShape.Cone,
                21.5f,
                0.785f,
                activeOnlyDuringCast: false,
                enemyOids: [OidOppressor, OidOppressor05],
                originAtTarget: false));

            // Photon Spaser: ct=4, ER=60 (+4.5y hitbox = 64.5f), xAxis=10 (halfWidth=5f), castSec=3.0.
            ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                AidPhotonSpaser,
                HazardShape.Rect,
                64.5f,
                5f,
                originSource: AoeOriginSource.SourceActor,
                defaultDurationSec: 3.0f));

            // Resin Bomb (helper 0x1165): ct=2, ER=5, targetArea=true, castSec=3.0.
            ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                AidResinBomb,
                HazardShape.Circle,
                5f,
                originSource: AoeOriginSource.CastLocation,
                defaultDurationSec: 3.0f));

            // Particle Collision (Alarum 0x1164): ct=2, ER=3, targetArea=false, castSec=3.0.
            ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                AidParticleCollision,
                HazardShape.Circle,
                3f,
                originSource: AoeOriginSource.SourceActor,
                defaultDurationSec: 3.0f));

            // Hydrothermal Missile Prey (HM 30, status 562): 4377 cast + 6x 4378 barrage spans ~12.0s after icon.
            // Keep clearActionId=0 so the first of 6 hits does not clear the spread early.
            ActivatePersistentComponent(new SpreadFromIconComponent(
                this,
                IconHydrothermalMissilePrey,
                radiusYalms: 5f,
                durationSec: 12.5f));

            // Self-Detonate (4383): 16s enrage raidwide when first Oppressor falls.
            // Use Raidwide (not Mitigation) so CombatHintsComponent registers 4383 in OwnedActionIds.
            ActivatePersistentComponent(new CombatHintsComponent(
                this,
                [
                    new CombatHintRule
                    {
                        Kind = CombatHintKind.Raidwide,
                        ActionId = AidSelfDetonate,
                        Severity = 5,
                        HintCode = "self_detonate"
                    }
                ]));
        }
    }
}
